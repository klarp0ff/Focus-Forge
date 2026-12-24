using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal static class SeparateTests {
        const string Prompt="Anarchy path\nРешения речных коммун";
        static int count;
        static void Check(bool success,string label){
            if(!success)throw new Exception("Separate tests failed: "+label);
            count++;
        }
        static void Reject(Action act,string label){
            try{act();}catch(InvalidDataException){count++;return;}
            throw new Exception("Expected rejection: "+label);
        }
        sealed class Mock:HttpMessageHandler {
            public string Body,Payload;
            public int Calls;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) {
                Calls++;
                Payload=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new HttpResponseMessage(HttpStatusCode.OK) {
                    Content=new StringContent(Body,Encoding.UTF8,"application/json")
                };
            }
        }
        static Map Content(int n,int paths){
            var outcomes=new[] {
                new Map{{"Regime","anarchism"},{"NewName","Федерация речных коммун"},{"Party","Советы"}},
                new Map{{"Regime","democratic"},{"NewName","Республика"},{"Party","Союз труда"}},
                new Map{{"Regime","keep"},{"NewName",""},{"Party",""}}
            }.Take(paths).ToArray();
            var rewards=ModWriter.Rewards.Keys.Concat(Extras.Rewards.Keys).ToArray();
            var nodes=Enumerable.Range(1,6*n).Select(i=>new Map {
                {"Id",i},{"Name","Событие "+i},{"Desc","Речные коммуны готовятся к посевной. В муниципалитетах обсуждают новый план развития сельского хозяйства."},
                {"Days",new[]{35,49,70}[i%3]},{"Reward",rewards[(i-1)%rewards.Length]}
            }).ToArray();
            return new Map{{"Title","Пути развития"},{"Outcomes",outcomes},{"Nodes",nodes}};
        }
        static string Response(Map map){
            return Plan.Json().Serialize(new{usage=new{prompt_tokens=2000,completion_tokens=3000},choices=new[]{new {finish_reason="stop",message=new{content=Plan.Json().Serialize(map)}}}});
        }
        static void Sample(int service,int n,int paths,int seed,string tag){
            string model=Ai.Models[service];
            string payload=Ai.Request(service,model,tag,Prompt,n,paths,seed);
            var req=(Map)Plan.Json().DeserializeObject(payload);
            var messages=(object[])req["messages"];
            string sys=(string)((Map)messages[0])["content"];
            Check(sys.StartsWith(Separate.Header,StringComparison.Ordinal)&&sys.Contains(Countries.All[tag]+" ("+tag+")"),"system prompt and country");
            Check((string)((Map)messages[1])["content"]==Prompt,"user prompt intact");
            Check(Extras.Rewards.Keys.All(x=>sys.Contains(x+" = ")),"new rewards in prompt");
            Check(sys.Contains("порядке Outcomes") && sys.Contains("ЛЮБОЙ") && sys.Contains("ВСЕ") && sys.Contains("ИСКЛ"),"paths and prerequisites");
            if(tag=="SWI")Check(sys.Contains("не имеет выхода к морю"),"landlocked context");
            var layout=Layout.Build(n,paths,seed);
            Check(layout.Count==6*n&&layout.Select((s,i)=>sys.Contains((i+1)+". "+s.Role)).All(x=>x),"all local plan nodes supplied");
            var format=(Map)req["response_format"];
            if(service==1)Check((string)format["type"]=="json_object","DeepSeek JSON");
            else {
                var def=(Map)format["json_schema"];
                var schema=(Map)def["schema"];
                var props=(Map)schema["properties"];
                Check((bool)def["strict"]&&!(bool)schema["additionalProperties"]&&props.Count==3,"strict exact fields");
                var nodes=(Map)props["Nodes"];var outcomes=(Map)props["Outcomes"];
                Check((int)nodes["maxItems"]==n*6&&(int)nodes["minItems"]==n*6,"node count in schema");
                Check((int)outcomes["maxItems"]==paths&&(int)outcomes["minItems"]==paths,"outcome count in schema");
                var fields=(Map)((Map)nodes["items"])["properties"];
                var keys=(object[])((Map)fields["Reward"])["enum"];
                Check(keys.Cast<string>().SequenceEqual(ModWriter.Rewards.Keys.Concat(Extras.Rewards.Keys)),"safe reward whitelist");
            }
            var billing=new Billing();
            var quote=billing.Quote(service,model,tag,Prompt,n,paths,seed);
            var old=billing.Quote(service,model,tag,Prompt,n);
            Check(quote.Input>old.Input&&quote.Output>old.Output&&quote.Cost>old.Cost&&quote.Reserve>old.Reserve,"larger quote");
            Check(quote.MaxInput>Encoding.UTF8.GetByteCount(payload)&&quote.MaxOutput==(int)req[service==0?"max_completion_tokens":"max_tokens"],"exact payload reserve");
            var mock=new Mock{Body=Response(Content(n,paths))};
            billing.Limit=quote.Reserve-0.00000001m;
            Reject(()=>Ai.Generate(service,model,"local-only",tag,Prompt,n,CancellationToken.None,mock,billing,paths,seed).GetAwaiter().GetResult(),"budget limit");
            Check(mock.Calls==0&&billing.Reserved==0m,"no request when blocked");
            billing.Limit=quote.Reserve;
            var plan=Ai.Generate(service,model,"local-only",tag,Prompt,n,CancellationToken.None,mock,billing,paths,seed).GetAwaiter().GetResult();
            Check(mock.Calls==1&&mock.Payload==payload&&billing.Spent>0m&&billing.Reserved==0,"one request as quoted");
            Check(plan.Regime=="anarchism"&&plan.NewName=="Федерация речных коммун"&&plan.Party=="Советы","first outcome");
            Check(plan.Paths==paths&&plan.Seed==seed&&plan.Alternatives.Count==paths-1&&plan.Alternatives[0].Regime=="democratic","alternative outcomes");
            Check(plan.N()==n&&plan.Nodes.Last().Name=="Событие "+6*n&&plan.Nodes.Any(f=>Extras.Rewards.ContainsKey(f.Reward)),"parsed nodes");
            var roundTrip=Plan.Json().Deserialize<Plan>(Plan.Json().Serialize(plan));
            roundTrip.Check();
            Check(Plan.Json().Serialize(roundTrip.LayoutInfo())==Plan.Json().Serialize(ColumnOrder.Apply(roundTrip,layout)),"serialized plan regenerates same graph");
            Console.WriteLine("Separate: "+tag+" "+(n*6)+" nodes, "+paths+" paths, "+quote.Input+"/"+quote.Output+" tokens, USD "+quote.Cost+" reserve "+quote.Reserve);
        }
        static void BadData(){
            var demo=Demo.Soviet();
            demo.Check();
            Check(demo.LayoutInfo()==null&&demo.Paths==0,"default legacy");
            demo.Nodes[0].Reward=Extras.Rewards.Keys.First();
            Reject(demo.Check,"new effect in legacy");
            string old=Ai.Request(0,Ai.Models[0],"SOV",Prompt,4);
            Check(old==Ai.Request(0,Ai.Models[0],"SOV",Prompt,4,0,0)&&!old.Contains(Separate.Header),"legacy request still default");
            foreach(var bad in new[]{new[]{5,2,0},new[]{11,2,0},new[]{8,1,0},new[]{8,4,0},new[]{8,3,-1},new[]{8,3,10000}})
                Reject(()=>Ai.Request(0,Ai.Models[0],"SOV",Prompt,bad[0],bad[1],bad[2]),"invalid parameters");
            foreach(Action<Map> mutate in new Action<Map>[]{
                d=>d["Seed"]=8, d=>d["Tag"]="GER", d=>d["Nodes"]=new object[0],d=>d["Outcomes"]=null,
                d=>((Map[])d["Nodes"])[0]["Id"]=2, d=>((Map[])d["Nodes"])[0]["Id"]="1",
                d=>((Map[])d["Nodes"])[0]["Days"]=36, d=>((Map[])d["Nodes"])[0]["Name"]="Событие 2",
                d=>((Map[])d["Nodes"])[0]["Reward"]="annex_country = FRA",
                d=>((Map[])d["Nodes"])[0]["Excludes"]=1, d=>((Map[])d["Nodes"])[1]["Desc"]="[ROOT.GetName]",
                d=>((Map[])d["Outcomes"])[1]["Party"]="$TOKEN$", d=>((Map[])d["Outcomes"])[1]["Regime"]="unknown",
                d=>((Map[])d["Outcomes"])[1]["NewName"]=new string('x',81),
                d=>((Map[])d["Outcomes"])[1]=((Map[])d["Outcomes"])[0]
            }){
                var content=Content(6,2);mutate(content);
                Reject(()=>Ai.Parse(Response(content),"SOV",6,2,28),"untrusted field");
            }
            var p=Ai.Parse(Response(Content(6,2)),"SOV",6,2,0);
            p.Alternatives.Clear();
            Reject(p.Check,"missing alternative in project");
        }
        public static void Run(){
            count=0;
            Sample(0,6,2,0,"SOV");
            Sample(1,8,3,259,"SWI");
            Sample(2,10,3,9999,"ITA");
            Sample(0,8,2,314,"SOV");
            BadData();
            Console.WriteLine("Passed "+count+" separate-mode checks with mock HTTP only.");
        }
    }
}
