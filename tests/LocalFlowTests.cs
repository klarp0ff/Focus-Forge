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
    internal static class LocalFlowTests {
        static void Check(bool ok){if(!ok)throw new Exception("Local pipeline assertion failed.");}
        sealed class Mock:HttpMessageHandler {
            public int Calls,Chats;
            public bool BadModel,BadReward;
            public string Model="qwen2.5:7b";
            static HttpResponseMessage Reply(object data){return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Plan.Json().Serialize(data),Encoding.UTF8,"application/json")};}
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
                Calls++;
                Check(req.RequestUri.Host=="127.0.0.1"&&req.RequestUri.Port==11434&&req.Headers.Authorization==null);
                var url=req.RequestUri.AbsolutePath;
                if(url=="/api/tags")return Reply(new{models=new[]{new{name=Model}}});
                var data=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                var root=(Map)Plan.Json().DeserializeObject(data);
                Check(!data.Contains("DO_NOT_SEND")&&!data.Contains("plugins")&&(string)root["model"]==Model);
                if(url=="/api/show")return Reply(new{remote_host=BadModel?"https://example.invalid":"",capabilities=new[]{"completion"}});
                Chats++;
                Check(url=="/api/chat"&&!(bool)root["stream"]);
                var fields=(Map)((Map)root["format"])["properties"];
                var a=new Map();
                foreach(string key in fields.Keys){
                    if(key=="NativeName")a[key]="Ellen Dale";
                    else if(key=="Name")a[key]="Эллен Дейл";
                    else if(key=="Bio")a[key]="Организует рабочие собрания.";
                    else if(key=="Title")a[key]="Сценарий";
                    else if(key=="Context"||key=="Appearance")a[key]="";
                    else if(key.StartsWith("P"))a[key]=new{Regime="democratic",Party="Партия "+key,NewName=""};
                    else if(key.StartsWith("F"))a[key]=new{Name="Заголовок "+key,Desc="Выборы в округе",Days=35,Reward=BadReward?"bad_reward":"mandate"};
                    else throw new Exception("Unexpected local key");
                }
                return Reply(new{model=Model,done=true,done_reason="stop",message=new{role="assistant",content=Plan.Json().Serialize(a)}});
            }
        }
        static Plan Run(Writer w,Mock m,int paths){
            var bill=new Billing{Limit=0m};
            var q=w.Quote(Ai.Local,m.Model,"USA","Выборы",36,paths,0,bill);
            Check(q.Fits&&q.Cost==0&&q.Reserve==0);
            Plan p=w.Generate(Ai.Local,m.Model,"DO_NOT_SEND","USA","Выборы",36,paths,0,CancellationToken.None,bill,null,m).GetAwaiter().GetResult();
            Check(bill.Spent==0m&&bill.Reserved==0m&&bill.Last==null);
            return p;
        }
        static void Refuse(Action act){try{act();}catch(InvalidDataException){return;}throw new Exception("Expected refusal");}
        internal static void Run(){
            foreach(var paths in new[]{0,2,4,13}){
                var w=new Writer{LeaderOn=paths>0};
                var m=new Mock();
                var p=Run(w,m,paths);
                Check(p.Nodes.Count==36&&p.Paths==paths&&(p.Chief!=null)==w.LeaderOn&&p.Flexible);
                Check(m.Chats==(w.LeaderOn?6:5)&&m.Calls==m.Chats+2&&m.Chats==w.Calls(36,paths,Ai.Local));
            }
            var cloud=new Mock{BadModel=true};Refuse(()=>Run(new Writer(),cloud,2));Check(cloud.Calls==2&&cloud.Chats==0);
            var conflict=new Mock();Refuse(()=>Run(new Writer{WebOn=true},conflict,2));Check(conflict.Calls==0);
            var invalid=new Mock{BadReward=true};Refuse(()=>Run(new Writer(),invalid,2));Check(invalid.Chats==1);
            Console.WriteLine("Local multi-part, optional leader and no-cloud dispatch OK.");
        }
    }
}
