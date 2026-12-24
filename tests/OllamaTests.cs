using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal static class OllamaTests {
        static int checks;
        const string Sentinel="must-never-leave-the-client";
        static string Json(object o){return Plan.Json().Serialize(o);}
        static void Check(bool success,string label){
            if(!success)throw new Exception("Ollama tests: "+label);
            checks++;
        }
        static void Error(Action f,string label,string term=""){
            try{f();}
            catch(InvalidDataException ex){Check(!ex.Message.Contains(Sentinel)&&ex.Message.Contains(term),label);return;}
            throw new Exception("Expected error: "+label);
        }
        sealed class Mock:HttpMessageHandler {
            public string Tags=Json(new{models=new object[]{
                new{name="qwen3:latest",model="qwen3:latest",details=new{format="gguf"}},
                new{name="qwen3"},new{model="team/llama3.2:q4_K_M"},
                new{name="test:cloud"},new{name="test:2b-CLOUD"},
                new{name="hosted",remote_host="https://example.invalid"},new{name="hosted2",remote_model="x"},
                new{name="nested",details=new{remote_host="upstream"}},
                new{name="alias",model="other:cloud"},new{name="bad/model//name"},
                new{name="embedding",capabilities=new[]{"embedding"}},null
            }});
            public string Show=Json(new{details=new{format="gguf"},capabilities=new[]{"completion","thinking"}});
            public string Chat=Json(new{model="qwen3:latest",done=true,done_reason="stop",
                message=new{role="assistant",content="{\"Title\":\"Совет\"}",thinking=Sentinel},
                eval_count=52,prompt_eval_count=120,prompt_eval_cached_count=30});
            public readonly List<string> Calls=new List<string>();
            public int Status=200;
            public string LastBody;
            public Exception Fail;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
                string path=req.RequestUri.AbsolutePath;
                Calls.Add(path);
                Check(req.RequestUri.AbsoluteUri=="http://127.0.0.1:11434"+path && new[]{"/api/tags","/api/show","/api/chat"}.Contains(path),"loopback path only");
                Check(req.Headers.Authorization==null&&!req.Headers.Contains("Cookie")&&!req.Headers.Contains("X-Api-Key"),"no credentials");
                Check(req.Method==(path=="/api/tags"?HttpMethod.Get:HttpMethod.Post),"HTTP method");
                LastBody=req.Content==null?"":await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                Check(!LastBody.Contains(Sentinel),"no key forwarding");
                if(Fail!=null)throw Fail;
                string data=path=="/api/tags"?Tags:path=="/api/show"?Show:Chat;
                var res=new HttpResponseMessage((HttpStatusCode)Status){Content=new StringContent(data,Encoding.UTF8,"application/json")};
                if(Status==302)res.Headers.Location=new Uri("https://example.invalid/");
                return res;
            }
        }
        static string Payload(string name,bool structured=true){
            object format=new{type="json_object"};
            if(structured)format=new{type="json_schema",json_schema=new{name="scenario",strict=true,schema=new{
                type="object",properties=new{Title=new{type="string"}},required=new[]{"Title"},additionalProperties=false}}};
            return Json(new{model=name,messages=new object[]{
                new{role="system",content="Верни один JSON.",api_key=Sentinel},new{role="user",content="Новый курс"}},
                api_key=Sentinel,headers=new{Authorization=Sentinel},response_format=format,max_tokens=3300});
        }
        static string Send(Mock mock,string name="qwen3",bool schema=true){
            return Ollama.Chat(Payload(name,schema),CancellationToken.None,mock).GetAwaiter().GetResult();
        }
        static string[] List(Mock mock){return Ollama.Models(CancellationToken.None,mock).GetAwaiter().GetResult();}
        static void Verify(Mock mock,string name="qwen3"){Ollama.Verify(name,CancellationToken.None,mock).GetAwaiter().GetResult();}
        public static void Run(){
            checks=0;
            var m=new Mock();
            Check(List(m).SequenceEqual(new[]{"qwen3:latest","team/llama3.2:q4_K_M"}),"local models only");
            Verify(m);
            Check(m.Calls.SequenceEqual(new[]{"/api/tags","/api/tags","/api/show"}),"verify exact sequence");
            Check(m.LastBody==Json(new{model="qwen3"}),"no autoswitch");
            string response=Send(m);
            Check(!response.Contains(Sentinel)&&(string)Ai.Content(response)["Title"]=="Совет","bridge to existing parser");
            var usage=(Map)((Map)Plan.Json().DeserializeObject(response))["usage"];
            Check((int)usage["prompt_tokens"]==120&&(int)usage["completion_tokens"]==52&&(int)((Map)usage["prompt_tokens_details"])["cached_tokens"]==30,"counter mapping");
            var native=(Map)Plan.Json().DeserializeObject(m.LastBody);
            var format=(Map)native["format"];
            var options=(Map)native["options"];
            Check((string)format["type"]=="object"&&!format.ContainsKey("json_schema")&&!(bool)format["additionalProperties"],"native schema");
            Check((string)native["model"]=="qwen3"&&!(bool)native["stream"]&&!(bool)native["truncate"],"native request");
            Check((int)options["num_predict"]==3300&&(int)options["num_ctx"]>=12288,"context and generation cap");
            Check((string)((Map)((object[])native["messages"])[1])["content"]=="Новый курс","prompt intact");
            Send(m,"qwen3:latest",false);
            Check((string)((Map)Plan.Json().DeserializeObject(m.LastBody))["format"]=="json","simple JSON");
            foreach(var bad in new[]{"","test:cloud","test:40b-cloud","foo-cloud:latest","test:CLOUD","cloud/foo","http://host/model","a:b:c","model@cloud","a/../b","x\n","bad model","-test"}){
                var h=new Mock();
                Error(()=>Verify(h,bad),"blocked name Verify");
                Error(()=>Send(h,bad),"blocked name Chat");
                Check(h.Calls.Count==0&&!Ollama.Valid(bad),"no network before name validation");
            }
            Check(Ollama.Valid("hf.co/example/Example-GGUF:Q4_K_M"),"local GGUF alias");
            var absent=new Mock();
            Error(()=>Verify(absent,"qwen3:8b"),"no automatic download");
            Check(absent.Calls.SequenceEqual(new[]{"/api/tags"}),"absent model stops");
            foreach(var data in new object[]{
                new{remote_model="x"},new{remote_host="https://example.invalid"},new{details=new{is_cloud=true}},
                new{modelfile="FROM qwen3:cloud"},new{capabilities=new[]{"embedding"}},new Map()
            })Error(()=>Verify(new Mock{Show=Json(data)}),"show metadata rejected");
            var alias=new Mock{Tags=Json(new{models=new[]{new{name="qwen3"}}})};
            Verify(alias,"qwen3:latest");
            var missing=new Mock{Tags=Json(new{models=new object[0]})};
            Check(List(missing).Length==0,"no local models");
            foreach(int status in new[]{302,400,401,402,403,404,413,429,500,503}){
                var h=new Mock{Status=status,Chat=Json(new{error=Sentinel})};
                Error(()=>Send(h),"HTTP status",status.ToString());
                Check(h.Calls.Count==1,"no retry or redirect");
            }
            foreach(var data in new object[]{
                new{done=true,message=new{content="{}"},remote_model="hosted"},
                new{done=true,message=new{content="{}"},model="another"},
                new{done=false,message=new{content="{}"}},new{done=true},new{done=true,message=new{content=""}},
                new{error=Sentinel}
            })Error(()=>Send(new Mock{Chat=Json(data)}),"invalid or remote chat");
            Error(()=>List(new Mock{Tags="not-json"}),"malformed tags");
            Error(()=>List(new Mock{Fail=new HttpRequestException(Sentinel)}),"offline","127.0.0.1");
            Error(()=>Send(new Mock{Fail=new TaskCanceledException()}),"timeout","15 минут");
            string shortReply=Send(new Mock{Chat=Json(new{done=true,done_reason="length",message=new{content="{"}})});
            Error(()=>Ai.Content(shortReply),"truncation recognised","не закончила");
            var cancelled=new Mock();
            try{
                Ollama.Chat(Payload("qwen3"),new CancellationToken(true),cancelled).GetAwaiter().GetResult();
                throw new Exception("Expected cancellation");
            }catch(OperationCanceledException){Check(cancelled.Calls.Count==0,"user cancellation");}
            Console.WriteLine("Passed "+checks+" Ollama checks with mock HTTP only.");
        }
    }
}
