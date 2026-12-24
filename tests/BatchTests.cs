using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal static class BatchTests {
        static int checks;
        static void Check(bool test,string name){if(!test)throw new Exception("Batch: "+name);checks++;}
        static void Bad(Action act,string name){
            try{act();}catch(InvalidDataException){checks++;return;}
            throw new Exception("Batch should reject "+name);
        }
        sealed class Mock:HttpMessageHandler {
            public int Calls,Offset,Outcomes;
            public long InputMax,OutputMax;
            public string Error="",Prompt="Anarchy path";
            public bool Extended;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
                Calls++;
                var json=Plan.Json();
                string payload=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                var body=(Map)json.DeserializeObject(payload);
                var messages=(object[])body["messages"];
                string s=(string)((Map)messages[0])["content"];
                Check((string)((Map)messages[1])["content"]==Prompt,"supplied prompt unchanged");
                Check(s.Contains("СССР (SOV)")&&s.Contains("Не пиши игровой код"),"context");
                Check(s.Contains("alliance = ")==Extended,"library scope");
                if(Calls>1)Check(s.Contains("Единый проект")&&s.Contains("Курс 1:"),"continuity");
                var lengths=Regex.Match(s,@"Сейчас верни ровно (\d+).*?Id от (\d+) до (\d+)");
                int n=int.Parse(lengths.Groups[1].Value);
                Check(n>0&&n<=36&&int.Parse(lengths.Groups[2].Value)==Offset+1&&int.Parse(lengths.Groups[3].Value)==Offset+n,"global ID bounds");
                var amount=Regex.Match(s,@"Outcomes \(массив длины (\d+)");
                int num=amount.Success?int.Parse(amount.Groups[1].Value):0;
                var format=(Map)body["response_format"];
                if((string)format["type"]=="json_schema"){
                    var fields=(Map)((Map)((Map)format["json_schema"])["schema"])["properties"];
                    Check(fields.ContainsKey("Title")== (Calls==1)&&fields.ContainsKey("Outcomes")== (num>0),"schema keys");
                    var arr=(Map)fields["Nodes"];
                    var ids=(Map)((Map)((Map)arr["items"])["properties"])["Id"];
                    Check((int)arr["minItems"]==n&&(int)arr["maxItems"]==n&&(int)ids["minimum"]==Offset+1&&(int)ids["maximum"]==Offset+n,"schema range");
                }
                InputMax+=Encoding.UTF8.GetByteCount(payload)+1024;
                OutputMax+=(int)body[body.ContainsKey("max_tokens")?"max_tokens":"max_completion_tokens"];
                var answer=new Map();
                if(Calls==1)answer["Title"]="Единый проект";
                if(num>0)answer["Outcomes"]=Enumerable.Range(Outcomes+1,num).Select(i=>new Map {
                    {"Regime",i==1?"anarchism":"democratic"},{"Party","Группа "+i},{"NewName","Страна "+i}
                }).ToArray();
                Outcomes+=num;
                var nodes=Enumerable.Range(Offset+1,n).Select(i=>new Map {
                    {"Id",i},{"Name",i==37?"Проект 1":"Проект "+i},{"Desc","История общественного движения и его хозяйственных инициатив."},
                    {"Days",49},{"Reward",Extended?"steel":"mandate"}
                }).ToArray();
                if(Error=="code")nodes[0]["Reward"]="add_manpower = 9999";
                if(Error=="extra")nodes[0]["Hidden"]="no";
                if(Error=="id")nodes[0]["Id"]=0;
                if(Error=="regime")((Map[])answer["Outcomes"])[0]["Regime"]="script";
                if(Error=="override"&&Calls==2)answer["Title"]="Перезапись";
                answer["Nodes"]=nodes;Offset+=n;
                var response=new Map{{"choices",new[]{new{finish_reason="stop",message=new{content=json.Serialize(answer)}}}}};
                if(Error!="missing")response["usage"]=new{prompt_tokens=2000,completion_tokens=300};
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json.Serialize(response),Encoding.UTF8,"application/json")};
            }
        }
        static Plan RunMock(Billing bill,Mock h,int total,int paths,int provider=0){
            return Batch.Generate(provider,Ai.Models[provider],"mock-only","SOV",h.Prompt,total,paths,71,CancellationToken.None,bill,null,h).GetAwaiter().GetResult();
        }
        static void Sample(int service,int number,int paths){
            var b=new Billing{Limit=100m};
            var h=new Mock{Extended=paths>0};
            if(number==73)h.Prompt+="\n"+new string('я',11000);
            var q=Batch.Quote(service,Ai.Models[service],"SOV",h.Prompt,number,paths,71,b);
            Check(q.Fits&&q.Reserve>q.Cost&&q.Cost>0,"positive quote");
            b.Limit=q.Reserve-0.000000001m;
            Bad(()=>RunMock(b,h,number,paths,service),"insufficient aggregate reserve");
            Check(h.Calls==0&&b.Spent==0m,"no call before full preflight");
            b.Limit=q.Reserve;
            Plan p=RunMock(b,h,number,paths,service);
            Check(h.Calls==Batch.Count(number)&&h.Offset==number&&p.Nodes.Count==number,"exact size");
            Check(p.LayoutInfo().Count==number&&p.Flexible&&p.Paths==paths&&p.Seed==71,"saved layout");
            Check(h.Outcomes==Math.Max(1,paths)&&p.Alternatives.Count==Math.Max(0,paths-1),"all courses");
            Check(p.Title=="Единый проект"&&p.Regime=="anarchism"&&p.Party=="Группа 1","one title");
            Check(q.MaxInput>=h.InputMax&&q.MaxOutput==h.OutputMax&&b.Reserved==0m&&b.Spent>0m,"conservative aggregate");
            Check(p.Nodes.Select(x=>x.Name).Distinct().Count()==number,"names deduplicated locally");
            if(number>=37)Check(p.Nodes[36].Name.StartsWith("Проект 1 · "),"cross-packet duplicate");
            Plan.Json().Deserialize<Plan>(Plan.Json().Serialize(p)).Check();
        }
        public static void Run(){
            checks=0;
            Sample(0,5,0); Sample(1,5,3); Sample(2,7,4); Sample(0,16,6);
            Sample(0,36,2); Sample(1,37,0); Sample(0,73,4); Sample(2,89,50); Sample(0,335,37);
            foreach(var error in new[]{"missing","extra","id","code","override","regime"}){
                var h=new Mock{Error=error,Extended=true};var b=new Billing();
                Bad(()=>RunMock(b,h,73,4),error);
                Check(h.Calls==(error=="override"?2:1),"no retry "+error);
                Check(error=="missing"?b.Reserved>0m:b.Spent>0m,"failure charged or held");
            }
            foreach(int paths in new[]{-1,1,6})Bad(()=>Batch.Quote(0,Ai.Models[0],"SOV","путь",7,paths,0,new Billing()),"bad paths");
            Bad(()=>Batch.Quote(0,Ai.Models[0],"SOV","путь",4,0,0,new Billing()),"too short");
            Check(!Batch.Quote(0,Ai.Models[0],"SOV","путь",5001,7,0,new Billing()).Fits,"large projection");
            Check(Batch.Count(Int32.MaxValue)==59652324,"overflow-safe packet count");
            Console.WriteLine("Passed "+checks+" custom tree checks with mock HTTP only.");
        }
    }
}
