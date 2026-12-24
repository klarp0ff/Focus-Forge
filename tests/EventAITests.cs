using System;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal static class EventAITests {
        const string Local="qwen2.5:7b",Gemini="google/gemini-3.7-flash";
        static void Check(bool ok,string field){if(!ok)throw new Exception("Event AI check failed - "+field);}
        static void Reject(Action operation){
            try{operation();}catch(InvalidDataException){return;}
            throw new Exception("Invalid event request accepted.");
        }
        static Plan Scenario(int n,int paths,bool english){
            var p=new Plan{Language=english?"english":"russian",Shape=1,Flexible=true,Tag="USA",Title=english?"A new start":"Новое начало",Regime="democratic",Party="Assembly",NewName="",Paths=paths};
            for(int i=1;i<paths;i++)p.Alternatives.Add(new Outcome{Regime="neutrality",Party="Bloc "+i,NewName=""});
            for(int i=1;i<=n;i++)p.Nodes.Add(new Focus{Name=(english?"Dockyard ":"Верфь ")+i.ToString(),Desc=english?"The workers have chosen shop stewards.":new string('я',412),Days=35,Reward="mandate"});
            if(n>=30)p.Nodes[n-1].WarTargets.Add("MEX");
            return p;
        }
        sealed class Mock:HttpMessageHandler {
            public int Calls;
            public string Fault;
            public BillQuote Quote;
            public List<int> Focuses=new List<int>();
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
                Calls++;
                string text=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                var body=(Map)Plan.Json().DeserializeObject(text);
                string model=(string)body["model"];
                Check(!text.Contains("synthetic-key")&&!body.ContainsKey("plugins"),"text request only");
                if(model==Local){
                    Check(req.RequestUri.Host=="127.0.0.1"&&req.Headers.Authorization==null&&body.ContainsKey("format"),"local privacy");
                }else{
                    Check(Quote.MaxInput>=Encoding.UTF8.GetByteCount(text)+1024,"bounded input");
                    Check((int)body[body.ContainsKey("store")?"max_completion_tokens":"max_tokens"]==Quote.MaxOutput,"output cap");
                    var format=(Map)body["response_format"];
                    Check((string)format["type"]==(model.StartsWith("deepseek-")?"json_object":"json_schema"),"service format");
                }
                var answer=new Map();
                var entries=new List<Map>();
                var user=(string)((Map)((object[])body["messages"])[1])["content"];
                if(Lang.En)Check(!Regex.IsMatch(text,@"[А-Яа-яЁё]"),"English instructions");
                foreach(Match row in Regex.Matches(user,@"(?m)^((?:World|Domestic)\d+) / F(\d+) - ")){
                    string slot=row.Groups[1].Value;
                    Focuses.Add(int.Parse(row.Groups[2].Value));
                    var item=new Map{{"Title","At the port "+slot},{"Desc","The delegates exchanged letters."},
                        {"Effect",Fault=="effect"?"annex_country":"power"},{"Option","A promising start."},{"PhotoQuery","New York harbor 1936"}};
                    if(Fault=="focus")item["Focus"]=5000;
                    if(Fault=="script")item["Desc"]="} code = {";
                    if(model==Gemini){
                        item["Slot"]=Fault=="slot"?"Unknown":slot;
                        entries.Insert(0,item);
                    }else answer[slot]=item;
                }
                if(entries.Count>0)answer["Events"]=entries;
                foreach(Match row in Regex.Matches(user,@"(?m)^(Flag\d+) - "))
                    answer[row.Groups[1].Value]=Fault=="url"?"https://example.invalid/flag":Fault=="party"?(row.Groups[1].Value=="Flag1"?"fascism":"NSDAP"):Fault=="blank"?"":"United States 1936";
                var message=new{role="assistant",content=Plan.Json().Serialize(answer)};
                object response=new{choices=new[]{new{message=message,finish_reason="stop"}},usage=new{prompt_tokens=900,completion_tokens=300,cost=.003m}};
                if(model==Local)response=new{model=model,done=true,done_reason="stop",message=message};
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Plan.Json().Serialize(response),Encoding.UTF8,"application/json")};
            }
        }
        static void Generate(Plan p,EventOptions o,int provider,string model,Mock mock,Billing bill){
            string prompt=Lang.En?"Public works after the election":"Новые верфи и законы после выборов";
            mock.Quote=EventAI.Quote(o,provider,model,p.Tag,prompt,p.Nodes.Count,p.Paths,bill);
            EventAI.Generate(p,o,provider,model,"synthetic-key",prompt,CancellationToken.None,bill,mock).GetAwaiter().GetResult();
        }
        public static void Run(string spool){
            bool previous=Lang.En;
            try{
                var all=new EventOptions{Domestic=true,World=true,Flags=true,WebImages=true};
                foreach(bool en in new[]{false,true}){
                    Lang.Test(en);
                    string[] models={"gpt-5.4-mini","deepseek-flash",Gemini,Local};
                    for(int i=0;i<models.Length;i++){
                        var p=Scenario(i==0?5:i==1?18:i==2?72:31,i==1?0:i==2?18:2,en);
                        var mock=new Mock();
                        var bill=new Billing{Limit=i==Ai.Local?0m:1m};
                        Generate(p,all,i,models[i],mock,bill);
                        Check(mock.Calls==1&&mock.Quote.Fits&&bill.Reserved==0m,"one dispatch");
                        Check(i==Ai.Local?mock.Quote.Reserve==0m&&bill.Spent==0m:mock.Quote.Reserve>=mock.Quote.Cost&&bill.Spent>0m,"budget");
                        int count=EventAI.PerKind(p.Nodes.Count);
                        Check(p.Events.Items.Count(e=>e.World)==count&&p.Events.Items.Count(e=>!e.World)==count,"types and counts");
                        Check(p.Events.Items.Select(e=>e.Focus).SequenceEqual(mock.Focuses)&&mock.Focuses.Distinct().Count()==2*count,"binding despite order");
                        Check(p.Flags.Count==Math.Min(EventAI.FlagLimit,Math.Max(1,p.Paths))&&p.Flags.All(f=>f.Art==null),"path suggestions");
                        if(p.Nodes.Count>=30)Check(p.Events.Items.Any(e=>e.World&&e.Focus==p.Nodes.Count),"war news");
                    }
                }
                var german=Scenario(12,2,true);
                german.Tag="GER";
                var paths=Layout.Choices(german.LayoutInfo());
                german.Nodes[paths[0]].Name="Restoration of the monarchy";german.Nodes[paths[1]].Name="A federal republic";
                foreach(var fault in new[]{"party","blank"}){
                    Generate(german,new EventOptions{Flags=true},2,Gemini,new Mock{Fault=fault},new Billing());
                    Check(german.Flags[0].Query=="German Empire"&&german.Flags[1].Query=="Germany","historical flags from branch context");
                }
                var plan=Scenario(36,2,true);
                var zero=new Billing{Limit=0m};
                var sender=new Mock();
                Generate(plan,new EventOptions{WebImages=true},2,Gemini,sender,zero);
                Check(!new EventOptions{WebImages=true}.Enabled&&sender.Calls==0,"no implicit network");
                Reject(()=>Generate(plan,all,2,Gemini,sender,zero));
                Check(sender.Calls==0&&!sender.Quote.Fits,"insufficient funds");
                foreach(string fault in new[]{"slot","effect","focus","script","url"}){
                    var pack=plan.Events;
                    var flags=plan.Flags;
                    Reject(()=>Generate(plan,all,2,Gemini,new Mock{Fault=fault},new Billing()));
                    Check(plan.Events==pack&&plan.Flags==flags,"transactional rejection");
                }
                Generate(plan,new EventOptions{World=true},2,Gemini,new Mock(),new Billing());
                var world=plan.Events;
                Check(world.Items.Count>0&&world.Items.All(e=>e.World)&&plan.Flags.Count==0,"world only");
                Generate(plan,new EventOptions{Flags=true},2,Gemini,new Mock(),new Billing());
                Check(plan.Flags.Count==2&&plan.Events==world,"flags only");
                Generate(plan,new EventOptions{Domestic=true},2,Gemini,new Mock(),new Billing());
                Check(plan.Events.Items.Count>0&&plan.Events.Items.All(e=>!e.World)&&plan.Flags.Count==2,"domestic only");
                Console.WriteLine("0.5 event generation, media suggestions, exact focus binding, billing and offline service mocks OK");
            }finally{Lang.Test(previous);}
        }
    }
}
