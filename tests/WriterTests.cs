using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Forge {
    internal static class WriterTests {
        const string Model="google/gemini-3.7-flash";
        static int checks;
        static void Check(bool good,string label){if(!good)throw new Exception("Writer: "+label);checks++;}
        static void Bad(Action act){try{act();}catch(InvalidDataException){checks++;return;}throw new Exception("Expected rejection");}
        sealed class Mock:HttpMessageHandler {
            public int Calls,Searches,Portraits,Stages;
            public bool Lost,Rejected,Leader,Web;
            public string Prompt="Четыре пути";
            static HttpResponseMessage Result(object data,HttpStatusCode status=HttpStatusCode.OK){
                return new HttpResponseMessage(status){Content=new StringContent(Plan.Json().Serialize(data),Encoding.UTF8,"application/json")};
            }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
                Calls++;
                string text=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                var body=(Map)Plan.Json().DeserializeObject(text);
                Check(!text.Contains("fake-test")&&req.Headers.Authorization.Parameter=="fake-test","key stays in header");
                if(req.RequestUri.AbsolutePath=="/api/v1/images"){
                    Portraits++;
                    Check(req.RequestUri.Host=="openrouter.ai"&&Stages==1&&!body.ContainsKey("plugins"),"picture is last");
                    Check((string)body["response_format"]=="b64_json"&&(string)body["output_format"]=="png"&&!text.Contains(Prompt)&&text.Contains("grey jacket"),"picture only gets appearance");
                    if(Rejected)return Result(new{error="denied"},HttpStatusCode.Forbidden);
                    using(var sample=new Bitmap(4,4))
                    using(var mem=new MemoryStream()){
                        sample.Save(mem,ImageFormat.Png);
                        return Result(new{data=new[]{new{b64_json=Convert.ToBase64String(mem.ToArray())}},usage=new{cost=.014m}});
                    }
                }
                if(body.ContainsKey("plugins")){
                    Searches++;
                    var plugin=(Map)((object[])body["plugins"])[0];
                    Check(Web&&(string)plugin["engine"]=="parallel"&&(int)plugin["max_results"]==2,"prelude-only search");
                }
                var messages=(object[])body["messages"];
                var system=(string)((Map)messages[0])["content"];
                var user=(string)((Map)messages[1])["content"];
                object answer;
                if(system.Contains("четырьмя строками")){
                    Check(user==Prompt&&Calls==1&&body.ContainsKey("plugins")==Web,"prompt before generation");
                    answer=new{Name="Эльза Линд",Bio="Избрана делегатами портовых мастерских.",Appearance="adult with a grey jacket",Context="Порт готовился к навигации."};
                }else{
                    Stages++;
                    if((string)body["model"]==Model){
                        var format=(Map)body["response_format"];
                        Check((string)format["type"]=="json_schema"&&!text.Contains("minItems")&&!text.Contains("maxItems")&&!text.Contains("\"enum\"")&&!text.Contains("minimum")&&!text.Contains("maximum"),"Gemini compact schema");
                        Check(system.Contains("ровно 11")&&system.Contains("mandate"),"Gemini rules retained in system message");
                    }
                    Check(!body.ContainsKey("plugins")&&user.Contains("Эльза Линд")==Leader&&user.Contains("навигации")==Web,"context passed once");
                    answer=new{Title="Съезд",Outcomes=Enumerable.Range(1,4).Select(n=>new{Regime=n==1?"anarchism":"democratic",Party="Блок "+n,NewName=""}).ToArray(),
                        Nodes=Enumerable.Range(1,11).Select(n=>new{Id=n,Name="Фокус "+n,Desc="Выборы делегатов.",Reward="mandate",Days=35}).ToArray()};
                }
                var message=new{content=Plan.Json().Serialize(answer),annotations=new[]{new{url_citation=new{url="https://example.org/article"}},new{url_citation=new{url="file:///ignored"}}}};
                var response=new Map{{"choices",new[]{new{message=message,finish_reason="stop"}}}};
                if(!Lost)response["usage"]=new{prompt_tokens=900,completion_tokens=200,cost=.003m};
                return Result(response);
            }
        }
        static Plan Run(Writer w,Billing b,Mock m,int provider=2){
            return w.Generate(provider,provider==2?Model:Ai.Models[provider],"fake-test","SOV",m.Prompt,11,4,0,CancellationToken.None,b,null,m).GetAwaiter().GetResult();
        }
        public static void Run(string spool){
            Check(Writer.SuggestPaths("Хочу 4 политических пути")==4&&Writer.SuggestPaths("четыре пути")==4&&Writer.SuggestPaths("СССР, 1936")==-1,"parse count");
            var err=Ai.Failure(400,"schema produces too many states and a private note","{}");
            Check(err.Contains("HTTP 400")&&err.Contains("JSON")&&!err.Contains("private"),"classified schema error without provider text");
            Check(Ai.Failure(400,"tool use is unsupported","{}").Contains("инструмент"),"tool error classified");
            var bill=new Billing();
            var rate=bill.Rates(2,Model);
            Check(rate.Input==.75m&&rate.Cached==.075m&&rate.Output==3.75m,"OpenRouter preset");
            var w=new Writer{LeaderOn=true,WebOn=true,PortraitOn=true};
            var m=new Mock{Leader=true,Web=true};
            var q=w.Quote(2,Model,"SOV",m.Prompt,11,4,0,bill);
            Check(q.Fits&&q.Web&&q.Cost>.019m&&q.Reserve>q.Cost&&w.Calls(11,4)==3,"composite quote");
            Bad(()=>w.Quote(2,Model+":online","SOV",m.Prompt,11,4,0,bill));
            Bad(()=>Run(w,bill,m,0));
            bill.Limit=q.Reserve-.00000001m;Bad(()=>Run(w,bill,m));
            Check(m.Calls==0&&bill.Spent==0,"no incomplete budget dispatch");
            bill.Limit=q.Reserve;
            var p=Run(w,bill,m);
            Check(m.Calls==3&&m.Searches==1&&m.Portraits==1&&bill.Spent==.02m&&bill.Reserved==0,"composite spend");
            Check(p.Chief.HasImage&&p.Sources.SequenceEqual(new[]{"https://example.org/article"})&&p.Research.Contains("Порт"),"project data");
            string folder=Path.Combine(spool,"writer");
            ModWriter.Write(folder,p);
            string script=File.ReadAllText(Path.Combine(folder,@"common\national_focus\ff_SOV.txt"));
            Check(script.Contains("recruit_character = FF_SOV_path1_leader")&&!script.Contains("path2_leader")&&script.IndexOf("promote_leader")<script.IndexOf("set_politics"),"primary path switch");
            Check(File.ReadAllText(Path.Combine(folder,Leader.CharacterFile)).Contains("FF_SOV_path1_leader")&&!Plan.Json().Serialize(p).Contains("fake-test"),"registered leader and no credentials");
            Check(script.Contains("FF_SOV_army_tt")&&script.Contains("FF_SOV_industry_tt"),"short tree rewards");
            var failed=new Mock{Leader=true,Web=true,Rejected=true};
            var b=new Billing();
            var textOnly=Run(w,b,failed);
            Check(!textOnly.Chief.HasImage&&textOnly.Nodes.Count==11&&w.Warning!=null&&b.Spent==.006m&&b.Reserved==0,"declined portrait preserves tree");
            var lost=new Mock{Leader=true,Web=true,Lost=true};
            Bad(()=>Run(w,b,lost));Check(lost.Calls==1&&b.Reserved>0,"uncertain prelude blocks more requests");
            foreach(int provider in new[]{0,1,2}){
                var solo=Run(new Writer{LeaderOn=true},new Billing(),new Mock{Leader=true},provider);
                Check(solo.Chief!=null&&!solo.Chief.HasImage&&solo.Sources.Count==0&&solo.Research==null,"no web, leader only");
            }
            var reference=Run(new Writer{WebOn=true},new Billing(),new Mock{Web=true});
            Check(reference.Chief==null&&reference.Sources.Count==1,"web without leader");
            var none=new Mock();var bare=Run(new Writer(),new Billing(),none);
            Check(none.Calls==1&&none.Searches==0&&none.Portraits==0&&bare.Chief==null,"off by default");
            foreach(int n in new[]{5,6,9,11,37,42,61,101,1000}){
                int paths=n==5?2:4;
                var model=ExampleGraph.Four(true);
                model.Paths=paths;
                model.Alternatives=model.Alternatives.Take(paths-1).ToList();
                model.Nodes=Enumerable.Range(1,n).Select(i=>new Focus{Name="Тест "+i,Desc="Контрольный фокус",Reward="mandate",Days=35}).ToList();
                IconPicker.Assign(model);
                string temp=Path.Combine(spool,"dynamic-"+n);
                ModWriter.Write(temp,model);
                var body=File.ReadAllText(Path.Combine(temp,@"common\national_focus\ff_SOV.txt"));
                Check(Regex.Matches(body,@"(?m)^\s*focus\s*=\s*\{").Count==n&&Regex.Matches(body,"recruit_character = ").Count==1&&body.Count(c=>c=='{')==body.Count(c=>c=='}'),"export "+n);
            }
            Console.WriteLine("Passed "+checks+" writer integration checks, offline.");
        }
    }
}
