using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal static class BillingTests {
        static int count;
        const string prompt="Anarchy path";
        static readonly DateTime peak=new DateTime(2026,1,5,7,0,0,DateTimeKind.Utc);
        static Billing Session(){return new Billing(()=>peak);}
        static void Check(bool success,string label){
            if(!success)throw new Exception("Billing test failed: "+label);
            count++;
        }
        static void Reject<T>(Action act,string label) where T:Exception {
            try{act();}catch(T){count++;return;}
            throw new Exception("Expected "+typeof(T).Name+" in "+label);
        }
        sealed class Mock:HttpMessageHandler {
            internal int Calls;
            internal int Status=200;
            internal string Body="{}";
            internal Action Intercept;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) {
                Calls++;
                if(Intercept!=null)Intercept();
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)Status) {
                    Content=new StringContent(Body,Encoding.UTF8,"application/json")
                });
            }
        }
        static Plan Dispatch(Billing session,Mock handler,int provider=0,string model=null,CancellationToken ct=default(CancellationToken)){
            if(handler==null)throw new ArgumentNullException("handler");
            return Ai.Generate(provider,model??Ai.Models[provider],"local-only","SOV",prompt,4,ct,handler,session).GetAwaiter().GetResult();
        }
        static string Response(object usage,bool valid=true){
            var demo=Demo.Soviet();
            var map=new Map{{"Title",demo.Title},{"Regime",demo.Regime},{"NewName",demo.NewName},{"Party",demo.Party}};
            for(int i=0;i<6;i++)map[Plan.Keys[i]]=demo.Nodes.Skip(4*i).Take(4).Select(f=>new{f.Name,f.Desc,f.Reward,f.Days}).ToArray();
            string content=valid?Plan.Json().Serialize(map):"not-json";
            return Plan.Json().Serialize(new{usage=usage,choices=new[]{new {finish_reason="stop",message=new{content=content}}}});
        }
        static BillQuote Preview(Billing b,int service=0){
            return b.Quote(service,Ai.Models[service],"SOV",prompt,4);
        }
        static void TestPreview(){
            var b=Session();
            Check(b.Limit==0.50m&&b.Remaining==0.50m&&b.Spent==0m&&b.Reserved==0m&&b.Last==null,"initial state");
            var q=Preview(b);
            Console.WriteLine("SOV preview: "+q.Input+" / "+q.Output+" approx USD "+q.Cost+" reserve "+q.Reserve);
            Check(Math.Abs(q.Input-2047)<50 && q.Output==1977 && q.Fits && q.Cost<q.Reserve,"24 focus calibration");
            Check(q.Cost==(q.Input*0.75m+1977*4.50m)/1000000m,"quoted price");
            Check(b.Quote(0,Ai.Models[0],"SOV",new string('я',3000),4).Input>q.Input+900,"prompt scaling");
            for(int service=0;service<3;service++)foreach(int n in new[]{2,4,10}){
                var qq=b.Quote(service,Ai.Models[service],"SOV",prompt,n);
                var req=Ai.Request(service,Ai.Models[service],"SOV",prompt,n);
                var args=(Map)Plan.Json().DeserializeObject(req);
                Check(qq.MaxOutput==(int)args[service==0?"max_completion_tokens":"max_tokens"],"max generated tokens unchanged");
                Check(qq.MaxInput>Encoding.UTF8.GetByteCount(req)&&qq.Reserve>qq.Cost && qq.Output<qq.MaxOutput,"reserve");
            }
            Check(b.Rates(1,"gpt-5.4-mini")==null,"provider specific model");
            var mock=new Mock{Body=Response(new{prompt_tokens=100,completion_tokens=200})};
            Reject<InvalidDataException>(()=>Dispatch(b,mock,0,"custom"),"unknown model blocked");
            Reject<InvalidDataException>(()=>b.SetRates(0,"custom",0m,0m,1m),"zero input");
            Reject<InvalidDataException>(()=>b.SetRates(0,"custom",0.5m,-1m,1m),"negative cache");
            Reject<InvalidDataException>(()=>b.SetRates(0,"custom",0.5m,0.1m,0m),"zero output");
            Check(mock.Calls==0 && b.Last==null,"never dispatched");
            b.SetRates(0,"custom",1.5m,0.1m,8m);
            Check(b.IsManual(0,"custom")&&b.Rates(1,"custom")==null,"manual price scope");
            Dispatch(b,mock,0,"custom");
            Check(b.Spent==0.00175m&&b.Reserved==0m&&mock.Calls==1,"custom cost");
            b.ResetRates(0,"custom");
            Check(b.Rates(0,"custom")==null&&!b.IsManual(0,"custom"),"reset");
        }
        static void TestAccounting(){
            var b=Session();
            var q=Preview(b);
            var mock=new Mock{Body=Response(new{prompt_tokens=2000,prompt_tokens_details=new{cached_tokens=1000},completion_tokens=500})};
            b.Limit=q.Reserve-0.00000001m;
            Reject<InvalidDataException>(()=>Dispatch(b,mock),"limit");
            Check(mock.Calls==0&&b.Spent==0m&&b.Reserved==0m&&!Preview(b).Fits,"blocked before transport");
            b.Limit=q.Reserve;
            mock.Intercept=()=>{
                Check(b.Reserved==q.Reserve&&b.Remaining==0m,"in-flight hold");
                var next=new Mock();
                Reject<InvalidDataException>(()=>Dispatch(b,next),"overlapping request");
                Check(next.Calls==0,"second transport blocked");
            };
            Check(Dispatch(b,mock).Nodes.Count==24 && mock.Calls==1,"successful request");
            Check(b.Input==2000&&b.Cached==1000&&b.Output==500&&b.Spent==0.003075m,"OpenAI cache accounting");
            Check(b.Reserved==0m&&b.Remaining==q.Reserve-b.Spent&&!b.Last.Uncertain&&!b.Last.ProviderCost,"hold released");
            b.Limit=0.5m;
            var invalid=new Mock{Body=Response(new{prompt_tokens=1200,prompt_cache_hit_tokens=1000,prompt_cache_miss_tokens=200,completion_tokens=700},false)};
            Reject<InvalidDataException>(()=>Dispatch(b,invalid,1),"bad tree");
            Check(b.Last.Cost==0.000906m && !b.Last.Uncertain && invalid.Calls==1,"DeepSeek charged before parse");
            var router=new Mock{Body=Response(new{cost=0.002345678m,prompt_tokens=101,completion_tokens=202})};
            Dispatch(b,router,2);
            Check(b.Last.ProviderCost&&b.Last.Cost==0.002345678m,"OpenRouter billed amount wins");
            Check(b.Input==3301&&b.Cached==2000&&b.Output==1402&&b.Spent==0.006326678m,"session cumulative");
            Dispatch(b,new Mock{Body=Response(new{cost="0.001"})},2);
            Check(b.Last.ProviderCost&&b.Last.Cost==0.001m&&b.Reserved==0m,"cost with no counts");
            Dispatch(b,new Mock{Body=Response(new{prompt_tokens=1000,completion_tokens=1000})},2);
            Check(!b.Last.ProviderCost && b.Last.Cost==0.00525m,"OpenRouter fallback");
            Dispatch(b,new Mock{Body=Response(new{cost=1m,prompt_tokens=100,completion_tokens=10})},2);
            Check(b.Remaining==0 && b.Spent>b.Limit,"provider overrun retained");
            Reject<InvalidDataException>(()=>Dispatch(b,mock),"further requests blocked");
        }
        static void TestFailures(){
            var b=Session();
            var mock=new Mock{Body=Response(null)};
            var q=Preview(b);
            Reject<OperationCanceledException>(()=>Dispatch(b,mock,0,null,new CancellationToken(true)),"cancelled before send");
            Check(b.Reserved==0 && mock.Calls==0,"pre-dispatch cancel unbilled");
            mock.Intercept=()=>{throw new OperationCanceledException();};
            Reject<OperationCanceledException>(()=>Dispatch(b,mock),"cancel after dispatch");
            Check(b.Last.Uncertain&&b.Reserved==q.Reserve&&b.Spent==0m&&mock.Calls==1,"hold on cancel");
            mock.Intercept=()=>{throw new HttpRequestException("test");};
            Reject<HttpRequestException>(()=>Dispatch(b,mock),"network error");
            Check(b.Reserved==2*q.Reserve&&b.Spent==0&&mock.Calls==2,"no automatic retry");
            mock.Intercept=null;
            Dispatch(b,mock);
            Check(b.Last.Uncertain&&b.Last.Reserved==q.Reserve&&b.Reserved==3*q.Reserve,"missing usage does not block plan");
            mock.Body="{";
            Reject<InvalidDataException>(()=>Dispatch(b,mock),"malformed 200");
            Check(b.Reserved==4*q.Reserve,"ambiguous 200");
            mock.Status=503;
            Reject<InvalidDataException>(()=>Dispatch(b,mock),"HTTP 503");
            Check(b.Reserved==5*q.Reserve,"unconfirmed 503");
            mock.Status=401;
            Reject<InvalidDataException>(()=>Dispatch(b,mock),"HTTP 401");
            Check(b.Reserved==5*q.Reserve&&!b.Last.Uncertain&&b.Spent==0,"rejected HTTP");
            b.Limit=b.Reserved;
            Reject<InvalidDataException>(()=>Dispatch(b,mock),"unresolved charges count against limit");
            foreach(var bad in new object[]{new{prompt_tokens=10,completion_tokens=-1},new{prompt_tokens=10,completion_tokens=1,prompt_cache_hit_tokens=15},new{prompt_tokens=10},new{prompt_tokens=10.4m,completion_tokens=20}}){
                var s=Session();
                Dispatch(s,new Mock{Body=Response(bad)});
                Check(s.Last.Uncertain&&s.Reserved==q.Reserve&&s.Spent==0,"invalid usage");
            }
        }
        static void TestPeak(){
            var b=Session();
            var off=new Billing(()=>peak.AddDays(5));
            for(int hour=0;hour<24;hour++)
                Check(Billing.PeakUtc(peak.Date.AddHours(hour))==new[]{1,2,3,6,7,8,9}.Contains(hour),"UTC hour "+hour);
            Check(!Billing.PeakUtc(peak.AddDays(5))&&!Billing.PeakUtc(peak.AddDays(6)),"weekend");
            Check(Preview(b,1).Cost==2*Preview(off,1).Cost&&Preview(b,1).Reserve==Preview(off,1).Reserve,"peak reserve");
            Check(off.Rates(1,"deepseek-v4-pro").Cached==0.022m,"pro cached rate");
            off.SetRates(1,Ai.Models[1],1m,0m,3m);
            Check(!Preview(off,1).PeakReserve && off.Rates(1,Ai.Models[1]).Output==3m,"manual override not discounted");
            off.ResetRates(1,Ai.Models[1]);
            Dispatch(off,new Mock{Body=Response(new{prompt_tokens=1200,prompt_cache_hit_tokens=1000,completion_tokens=700})},1);
            Check(off.Spent==0.000453m,"off peak billed");
        }
        public static void Run(){
            count=0;
            TestPreview(); TestAccounting(); TestFailures(); TestPeak();
            Console.WriteLine("Passed "+count+" billing checks with mock HTTP only.");
        }
    }
}
