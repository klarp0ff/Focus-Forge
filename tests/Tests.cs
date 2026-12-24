using System;
using System.Text;
using System.Text.RegularExpressions;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal static class Tests {
        static int checks;
        static string work = AppDomain.CurrentDomain.BaseDirectory;
        static string spool = Path.Combine(work,"run-" + Guid.NewGuid().ToString("N"));
        static void Assert(bool ok, string name) {
            if(!ok) throw new Exception("FAILED: "+name);
            checks++;
        }
        const string token = "synthetic-placeholder-no-key";
        const string prompt = "Anarchy path | Проект «Съезд»";
        class LocalOnly : HttpMessageHandler {
            public int Calls;
            public string Body,Url,Bearer,Content;
            public int Status;
            public LocalOnly(string content,int status=200){Content=content;Status=status;}
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) {
                ct.ThrowIfCancellationRequested();
                Calls++;
                Body=await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                Url=request.RequestUri.AbsoluteUri;
                Bearer=request.Headers.Authorization.ToString();
                return new HttpResponseMessage((HttpStatusCode)Status) {
                    Content = new StringContent(Content,Encoding.UTF8,"application/json")
                };
            }
        }
        static Plan Generate(LocalOnly stub,int provider=0,string tag="SOV",int n=4,string key=token) {
            if(stub==null)throw new ArgumentNullException("stub");
            return Ai.Generate(provider,Ai.Models[provider],key,tag,prompt,n,CancellationToken.None,stub).GetAwaiter().GetResult();
        }
        static JsonMap Content(int n,string regime) {
            var map=new JsonMap {{"Title","Сценарий "+n},{"Regime",regime},{"Party","Союз труда"},{"NewName","Республика"}};
            int j=0;
            var rewards=ModWriter.Rewards.Keys.ToList();
            foreach(string group in Plan.Keys){
                var a=new JsonMap[n];
                for(int i=0;i<n;i++,j++){
                    a[i]=new JsonMap {
                        {"Name","План "+group+" "+i},
                        {"Desc","Учебный сценарий для проверки схемы JSON. Объединённые мастерские примут первый заказ."},
                        {"Days",new[]{35,49,70}[i%3]},
                        {"Reward",rewards[j%rewards.Count]}
                    };
                }
                map[group]=a;
            }
            return map;
        }
        static string Response(object value,string reason="stop"){
            return Plan.Json().Serialize(new{choices=new[]{new{finish_reason=reason,message=new{content=value}}}});
        }
        static void Expect<T>(Action act,string title,string contains="") where T:Exception {
            try{act();}catch(T e){
                Assert(!e.Message.Contains(token) && e.Message.Contains(contains),title+" failure message");
                return;
            }
            throw new Exception("FAILED: unexpectedly accepted "+title);
        }
        static void TestBadData(){
            var obj=Content(4,"anarchism");
            string valid=Plan.Json().Serialize(obj);
            foreach(string broken in new[]{"","{","null","[]","{}",@"{""choices"":[]}",Response("["),Response(null),Response("{}", "length"),Response("plain text"),Response("{}", "content_filter")}){
                Expect<InvalidDataException>(()=>Generate(new LocalOnly(broken)), "bad or truncated JSON");
            }
            foreach(int status in new[]{400,401,402,403,404,422,429,500,302}){
                var handler=new LocalOnly(token,status);
                Expect<InvalidDataException>(()=>Generate(handler),"HTTP error","HTTP "+status);
                Assert(handler.Calls==1,"no duplicate request");
            }
            var zero=new LocalOnly(Response(valid));
            Expect<InvalidDataException>(()=>Generate(zero,0,"SOV",4,"key\r\nvalue"),"invalid auth");
            Expect<InvalidDataException>(()=>Generate(zero,0,"../",4),"invalid country");
            Expect<InvalidDataException>(()=>Generate(zero,0,"SOV",11),"size upper bound");
            Expect<InvalidDataException>(()=>Generate(zero,0,"SOV",1),"size lower bound");
            Assert(zero.Calls==0,"invalid input blocked before request");
            var bad=new List<Action<JsonMap>>{
                o=>o["extra"]="untrusted",o=>o["Regime"]="new_state",o=>o["Title"]=" ",
                o=>o["Title"]="[ROOT.GetName]",o=>o["Party"]="$token$",o=>o["NewName"]="a\\b",
                o=>o["Tag"]="GER",o=>o["air"]=new object[0],o=>o["navy"]=null, o=>o.Remove("Title"),
                o=>((JsonMap[])o["army"])[0]["Days"]=7,
                o=>((JsonMap[])o["army"])[0]["Days"]="35",
                o=>((JsonMap[])o["army"])[0]["Reward"]="add_manpower = 99999999",
                o=>((JsonMap[])o["army"])[0]["Desc"]="} { ",
                o=>((JsonMap[])o["army"])[0]["Desc"]=new string('a',421),
                o=>((JsonMap[])o["army"])[0]["Name"]=new string('a',56),
                o=>((JsonMap[])o["army"])[0]["Name"]="ПЛАН AIR 1",
                o=>((JsonMap[])o["army"])[0]["Name"]="look\u202e",
                o=>((JsonMap[])o["army"])[0]["script"]="",
                o=>((JsonMap[])o["army"])[0]=null
            };
            foreach(var mutate in bad){
                var v=Content(4,"anarchism");mutate(v);
                Expect<InvalidDataException>(()=>Generate(new LocalOnly(Response(Plan.Json().Serialize(v)))),"untrusted field");
            }
            Console.WriteLine("Invalid payload / provider handling OK");
        }
        static Plan Sample(int i,int n,string tag,string regime) {
            var result=Content(n,regime);
            var stub=new LocalOnly(Response(Plan.Json().Serialize(result)));
            Plan p=Generate(stub,i,tag,n);
            Assert(stub.Calls==1 && stub.Bearer=="Bearer "+token && !stub.Body.Contains(token),"token isolated");
            string host=new []{"api.openai.com","api.deepseek.com","openrouter.ai"}[i];
            Assert(stub.Url.StartsWith("https://"+host+"/")&&stub.Url.EndsWith("/chat/completions"),"endpoint");
            var req=(JsonMap)Plan.Json().DeserializeObject(stub.Body);
            Assert((string)req["model"]==Ai.Models[i],"model");
            var messages=(object[])req["messages"];
            var sys=(JsonMap)messages[0];
            var usr=(JsonMap)messages[1];
            Assert((string)sys["role"]=="system"&&((string)sys["content"]).Contains(Countries.All[tag]+" ("+tag+")"), "system prompt country");
            Assert((string)usr["role"]=="user"&&(string)usr["content"]==prompt,"user prompt");
            var format=(JsonMap)req["response_format"];
            if(i==1) Assert((string)format["type"]=="json_object"&&req.ContainsKey("max_tokens"),"json_object");
            else {
                Assert((string)format["type"]=="json_schema","schema");
                var def=(JsonMap)format["json_schema"];
                var schema=(JsonMap)def["schema"];
                var props=(JsonMap)schema["properties"];
                Assert((bool)def["strict"]&&!(bool)schema["additionalProperties"]&&props.Count==10,"strict response");
                foreach(string k in Plan.Keys){
                    var branch=(JsonMap)props[k];
                    Assert((int)branch["minItems"]==n&&(int)branch["maxItems"]==n,"schema length");
                }
                if(i==0)Assert(!(bool)req["store"]&&req.ContainsKey("max_completion_tokens"),"OpenAI parameters");
                else Assert(req.ContainsKey("max_tokens"),"OpenRouter parameters");
            }
            Assert(p.Nodes.Count==6*n && p.N()==n && p.Tag==tag && p.Country==Countries.All[tag]&& p.Regime==regime,"response count and country");
            for(int j=0;j<p.Nodes.Count;j++)Assert(p.Nodes[j].Name=="План "+Plan.Keys[j/n]+" "+j%n,"branch order");
            var path=Path.Combine(spool,tag+"-"+regime+"-"+n);
            ModWriter.Write(path,p);
            ValidateTree(path,p);
            Console.WriteLine("Simulated "+Ai.Providers[i]+" "+tag+" "+regime+" "+p.Nodes.Count+" OK");
            return p;
        }
        static void ValidateTree(string path,Plan p){
            string script=File.ReadAllText(Path.Combine(path,"common","national_focus","ff_"+p.Tag+".txt"));
            string[] parts=Regex.Split(script,@"(?m)^\s*focus\s*=\s*\{");
            Assert(script.Count(c=>c=='{')==script.Count(c=>c=='}') && parts.Length==p.Nodes.Count+1,"braces and focus count");
            Assert(script.Contains("tag = "+p.Tag) && !script.Contains(token) && !script.Contains("@ID@"),"tag applied and secret absent");
            Assert((p.Regime=="anarchism")==script.Contains("ideology = anarchism"),"anarchist council");
            Assert((p.Tag=="SOV")==script.Contains("SOV_remove_paranoia_effect"),"Soviet effects isolated");
            Assert((p.Regime!="keep")==parts[p.N()].Contains("set_politics ="),"government transition");
            for(int i=1;i<parts.Length;i++){
                string prefix="FF_"+p.Tag+"_";
                Assert(parts[i].Contains("id = "+prefix+i.ToString("D2")),"ordered id");
                int parent=(i>p.N() && ((i-1)%p.N())==0)?p.N():i-1;
                Assert(parent==0?!parts[i].Contains("prerequisite"):parts[i].Contains("prerequisite = { focus = "+prefix+parent.ToString("D2")+" }"),"prerequisite");
                Assert(parts[i].Contains("cost = "+p.Nodes[i-1].Days/7),"days");
            }
            foreach(string lang in new[]{"russian","english"}){
                var file=Path.Combine(path,"localisation",lang,"ff_"+p.Tag+"_l_"+lang+".yml");
                Assert(File.ReadAllBytes(file).Take(3).SequenceEqual(Encoding.UTF8.GetPreamble()),"BOM");
                string t=File.ReadAllText(file);
                Assert(t.StartsWith("l_"+lang+":")&&!t.Contains(token),"localisation language");
                foreach(var item in p.Nodes)Assert(t.Contains(item.Name)&&t.Contains(item.Desc),"focus text localised");
            }
            Expect<IOException>(()=>ModWriter.Write(path,p),"nonempty staging");
        }
        static void InstallRoundTrip(Plan first,Plan second){
            string root=Path.Combine(spool,"тестовая папка");
            Directory.CreateDirectory(root);
            string desc=Path.Combine(root,"descriptor.mod");
            Expect<IOException>(()=>Install.Commit(root,first),"missing descriptor");
            File.WriteAllText(desc,"name=\"Another mod\"");
            Expect<IOException>(()=>Install.Commit(root,first),"mismatched descriptor");
            string descriptor="version=\"1\"\nname=\""+Install.Name+"\"\n";
            File.WriteAllText(desc,descriptor);
            string[] files=Install.Owned.Select(x=>Path.Combine(root,x)).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(files[0]));
            string other=Path.Combine(Path.GetDirectoryName(files[0]),"other.txt");
            File.WriteAllText(other,"unrelated");
            Install.Commit(root,first);
            Assert(files.All(File.Exists),"all components present");
            var original=files.Select(File.ReadAllBytes).ToArray();
            Assert(Plan.Load(files[3]).Tag==first.Tag,"first project");
            string meta=Path.Combine(root,".focusforge");
            string history=Path.Combine(meta,"history");
            Assert(!Directory.Exists(history),"no backup on clean install");
            Install.Commit(root,second);
            Assert(Plan.Load(files[3]).Nodes.Count==second.Nodes.Count && Plan.Load(files[3]).Tag==second.Tag,"project updated");
            Assert(!File.ReadAllText(files[0]).Contains("FF_"+first.Tag+"_")&&File.ReadAllText(files[0]).Contains("FF_"+second.Tag+"_"),"one tree active");
            string prev=Directory.GetDirectories(history).Single();
            for(int i=0;i<files.Length;i++){
                string path=Path.Combine(prev,i==3?"project.json":Path.GetFileName(files[i])+".bak");
                Assert(File.ReadAllBytes(path).SequenceEqual(original[i]),"backup exact");
            }
            Assert(File.ReadAllText(desc)==descriptor&&File.ReadAllText(other)=="unrelated","unrelated files preserved");
            var current=files.Select(File.ReadAllBytes).ToArray();
            using(var held=File.Open(files[0],FileMode.Open,FileAccess.Read,FileShare.Read)){
                Expect<IOException>(()=>Install.Commit(root,first),"locked tree");
            }
            for(int i=0;i<files.Length;i++)Assert(current[i].SequenceEqual(File.ReadAllBytes(files[i])),"partial write rollback");
            File.AppendAllText(files[0],"\n# manual edit");
            var manuallyEdited=File.ReadAllBytes(files[0]);
            Expect<IOException>(()=>Install.Commit(root,first),"manual change");
            Assert(manuallyEdited.SequenceEqual(File.ReadAllBytes(files[0])),"manual edits intact");
            for(int i=1;i<files.Length;i++)Assert(current[i].SequenceEqual(File.ReadAllBytes(files[i])),"remaining files intact");
            File.Move(files[1],files[1]+".aside");
            Expect<IOException>(()=>Install.Commit(root,first),"partial install");
            Assert(!File.Exists(files[1]),"partial set refused");
            Assert(!Directory.GetDirectories(meta,"build-*").Any()&&!Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories).Any(),"clean stages");
            Console.WriteLine("Surrogate install / update / backup / rollback / edit refusal OK");
        }
        static void Main() {
            Lang.Test(false);
            Assert(new DirectoryInfo(work).Name == "work", "test root");
            Directory.CreateDirectory(spool);
            string stage=Path.Combine(work,"teststage");
            if(Directory.Exists(stage)) stage=Path.Combine(spool,"teststage");
            Plan demo=Demo.Soviet();
            demo.Check();
            var exported=Path.Combine(spool,"saved.json");
            Install.SaveProject(exported,demo);
            Assert(Plan.Load(exported).Tag=="SOV","save and reload");
            Install.SaveProject(exported,demo);
            Assert(Plan.Load(exported).Nodes.Count==24,"save an existing project");
            var unrelated=Path.Combine(spool,"unrelated.json");
            File.WriteAllText(unrelated,"{}");
            Expect<IOException>(()=>Install.SaveProject(unrelated,demo),"protect unrelated JSON");
            Assert(File.ReadAllText(unrelated)=="{}","unrelated project untouched");
            Expect<IOException>(()=>Install.SaveProject(Path.Combine(spool,"wrong.txt"),demo),"enforce extension");
            ModWriter.Write(stage,demo);
            Console.WriteLine("Created "+stage);
            ValidateTree(stage,demo);
            var tiny=Sample(0,2,"FRA","democratic");
            Sample(1,4,"SOV","anarchism");
            Sample(2,10,"GER","keep");
            Sample(1,4,"USA","neutrality");
            Sample(0,4,"SPR","communism");
            Sample(2,4,"ITA","fascism");
            TestBadData();
            InstallRoundTrip(demo,tiny);
            BillingTests.Run();
            RestoreTests.Run(spool);
            Extras.Check();
            LayoutTests.Run();
            SeparateTests.Run();
            BranchTests.Run(spool);
            FlexibleLayoutTests.Run();
            IconTests.Run();
            BatchTests.Run();
            LeaderTests.Run(spool);
            WriterTests.Run(spool);
            LocationTests.Run(spool);
            OllamaTests.Run();
            LocalFlowTests.Run();
            ColumnTests.Run();
            DecisionTests.Run();
            InfluenceTests.Run();
            WarEffectTests.Run();
            UpdateTests.Run(spool);
            OrganicTests.Run();
            PortraitSearchTests.Run();
            Release43Tests.Run(spool);
            EventTests.Run(spool);
            EventAITests.Run(spool);
            MediaTests.Run(spool);
            BookmarkFileTests.Run();
            BookmarkTests.Run(spool);
            Console.WriteLine("Passed "+checks+" checks");
        }
    }
}
