using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal static class UpdateTests {
        const string Model="google/gemini-3.7-flash";
        static void Check(bool ok,string name){if(!ok)throw new Exception("0.4.2 "+name);}
        static void Reject(Action action){
            try{action();}catch(InvalidDataException){return;}catch(IOException){return;}
            throw new Exception("0.4.2 accepted invalid input");
        }
        sealed class Mock:HttpMessageHandler {
            public bool Invalid;
            public int Calls;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
                var text=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                var body=(Map)Plan.Json().DeserializeObject(text);
                var user=(string)((Map)((object[])body["messages"])[1])["content"];
                Check(!text.Contains("synthetic-key")&&!body.ContainsKey("plugins"),"privacy");
                object answer;
                if(++Calls==1){
                    Check(text.Contains("LeaderName")&&!text.Contains("scenario_decisions"),"tree schema");
                    answer=new{Title="Советы",Outcomes=new[]{
                        new {Regime="communism",NewName="",Party="Советы",LeaderName="Анна Левина"},
                        new {Regime="communism",NewName="",Party="Советы",LeaderName="Антон Крюков"}},
                        Nodes=Enumerable.Range(1,11).Select(i=>new{Id=i,Name="Шаг "+i,Desc="Выборы в совете.",Days=35,Reward="mandate"}).ToArray()};
                }else{
                    Check(Calls==2&&text.Contains("scenario_decisions")&&user.Contains("Шаг 1"),"additional request");
                    answer=new{Title="Рабочие мастерские",Items=new[]{
                        new{Title="Собрать совет",Desc="Голосование по цехам.",Effect="stability",Power=25,Requires=0,Unlock=0,Cooldown=0},
                        new{Title="Провести учения",Desc="Совместные манёвры.",Effect=Invalid?"add_factories":"training",Power=45,Requires=1,Unlock=1,Cooldown=60},
                        new{Title="Собрать отряд",Desc="Поддержка добровольцев.",Effect="army",Power=40,Requires=2,Unlock=0,Cooldown=0}}};
                }
                var response=new{choices=new[]{new{message=new{content=Plan.Json().Serialize(answer)},finish_reason="stop"}},usage=new{prompt_tokens=900,completion_tokens=300,cost=.003m}};
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Plan.Json().Serialize(response),Encoding.UTF8,"application/json")};
            }
        }
        static Plan Request(Writer w,Billing b,MechanicOptions options,Mock mock){
            return w.Generate(2,Model,"synthetic-key","USA","Распространять социализм на Британию и Францию",11,2,2,CancellationToken.None,b,null,mock,options).GetAwaiter().GetResult();
        }
        static void Conflicts(string spool){
            Reject(()=>Wars.Read("/war SOV","SOV"));
            Reject(()=>Wars.Read("/war ZZZ","USA"));
            Reject(()=>Wars.Read("/civilwar communism /civilwar neutrality","USA"));
            var p=ExampleGraph.Soviet();
            Wars.Apply(p,"Сначала /civilwar democratic, затем /WAR FRA и /war ENG. /war fra");
            p.Check();
            Check(p.Nodes.Count(n=>n.CivilWar=="democratic")==1&&p.Nodes.Sum(f=>f.WarTargets.Count)==2,"command fallback and dedup");
            var graph=p.LayoutInfo();
            int id=p.Nodes.FindIndex(f=>f.WarTargets.Contains("FRA"));
            Check(graph[id].Group==1,"diplomatic declaration");
            p.Nodes[id].Influences.Add(new Influence{Target="POL",Points=10,Ideology="auto"});
            var root=Path.Combine(spool,"wars");
            ModWriter.Write(root,p);
            var text=File.ReadAllText(Path.Combine(root,@"common\national_focus\ff_SOV.txt"));
            var node=Regex.Split(text,@"(?m)^\s*focus\s*=\s*\{").Skip(1).ElementAt(id);
            Check(text.Contains("start_civil_war")&&text.Contains("declare_war_on = { target = ENG")&&node.Contains("declare_war_on = { target = FRA"),"export war declarations");
            Check(Regex.Matches(node,"available =").Count==1&&node.Contains("has_completed_focus")&&node.Contains("has_truce_with"),"combined gate");
            var unresolved=Demo.Soviet();
            Wars.Apply(unresolved,"/war");
            Check(unresolved.NeedsWarTarget,"manual choice required");
            Reject(()=>Wars.Ready(unresolved));Reject(()=>Wars.Resolve(unresolved,"SOV"));
            Reject(()=>Install.SaveProject(Path.Combine(spool,"pending-war.json"),unresolved));
            Wars.Resolve(unresolved,"POL");Wars.Ready(unresolved);
            Check(unresolved.Nodes.Any(f=>f.WarTargets.Contains("POL")),"manual target");
            var inferred=Demo.Soviet();
            Wars.Apply(inferred,"Война с Финляндией /war");
            Check(inferred.Nodes.Any(f=>f.WarTargets.Contains("FIN")),"requested enemy from narrative");
            var suggested=Demo.Soviet();
            var proposal=suggested.Nodes[1];proposal.Name="Объявление войны";
            Wars.Propose(suggested,proposal,new Map{{"Conflict","war FRA"}});
            Wars.Propose(suggested,suggested.Nodes[2],new Map{{"Conflict","war GER } tag = POL"}});
            Wars.Apply(suggested,"Новый курс");
            Check(proposal.WarTargets.SequenceEqual(new[]{"FRA"})&&suggested.Nodes[2].WarTargets.Count==0,"optional suggestion and invalid script");
            Wars.Apply(suggested,"мирный путь без войн");
            Check(!suggested.Nodes.Any(f=>f.WarTargets.Count!=0),"peace");
            var mock=new Mock();
            var automatic=new Writer().Generate(2,Model,"synthetic-key","USA","/civilwar /war MEX",11,2,2,CancellationToken.None,new Billing(),null,mock).GetAwaiter().GetResult();
            Check(mock.Calls==1&&automatic.Nodes.Any(n=>n.CivilWar=="auto")&&automatic.Nodes.Any(n=>n.WarTargets.Contains("MEX")),"required commands even without model fields or extra calls");
            Console.WriteLine("Mandatory and optional war commands, manual target, combined gates OK");
        }
        public static void Run(string spool){
            Conflicts(spool);
            var w=new Writer();
            var b=new Billing();
            var options=new MechanicOptions{Create=true,Chain=true};
            string prompt="Распространять социализм на Британию и Францию";
            var estimate=w.Quote(2,Model,"USA",prompt,11,2,2,b,options);
            var plain=w.Quote(2,Model,"USA",prompt,11,2,2,b);
            Check(estimate.Reserve>plain.Reserve&&estimate.Cost>plain.Cost&&w.Calls(11,2,2,Model,options)==2,"budget");
            b.Limit=plain.Reserve;
            var mock=new Mock();
            Reject(()=>Request(w,b,options,mock));
            Check(mock.Calls==0&&b.Spent==0,"reject before dispatch");
            b.Limit=estimate.Reserve;
            Plan p=Request(w,b,options,mock);
            Check(mock.Calls==2&&p.Mechanics.Items.Count==3&&b.Spent==.006m&&b.Reserved==0&&w.Warning==null,"charge");
            Check(p.Nodes.Sum(f=>f.Influences.Count)==2&&p.LeaderName(1)=="Антон Крюков"&&p.Chief.Female,"roles");
            var failed=Request(w,new Billing(),options,new Mock{Invalid=true});
            Check(failed.Nodes.Count==11&&failed.Mechanics.Items.Count==0&&w.Warning!=null,"optional validation failure preserves tree");
            var old=ExampleGraph.Soviet();
            var pick=Layout.Choices(old.LayoutInfo());
            old.Nodes[pick[0]].Name="Фракция Левиной";
            old.Nodes[pick[0]].Desc="Анна Левина предлагает ввести свободные выборы.";
            Check(Succession.Import(old)==1&&old.LeaderName(0)=="Анна Левина","legacy upgrade");
            old.Chief=null;
            Check(Succession.Import(old)==0,"respect cleared candidate");
            string root=Path.Combine(spool,"isolated042");Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root,"descriptor.mod"),"name=\""+Install.Name+"\"\n");
            Install.Commit(root,old);
            var data=new byte[156*210*4];for(int i=3;i<data.Length;i+=4)data[i]=255;
            p.Chief.Pixels=p.LeaderAt(1).Pixels=Convert.ToBase64String(data);
            Install.Commit(root,p);
            string dds=Path.Combine(root,Leader.Portrait(2)),gfx=Path.Combine(root,Leader.ArtFiles[1]),dec=Path.Combine(root,Decisions.ChoiceFile);
            Check(File.Exists(dds)&&File.ReadAllText(gfx).Contains(Leader.Sprite(2))&&File.ReadAllText(dec).Contains("days_re_enable = 60"),"optional files");
            var tree=File.ReadAllText(Path.Combine(root,Install.Owned[0]));
            var blocks=Regex.Split(tree,@"(?m)^\s*focus\s*=\s*\{").Skip(1).ToList();
            var graph=p.LayoutInfo();
            var ids=Layout.Choices(graph);
            for(int i=0;i<2;i++)Check(blocks[ids[i]].Contains("promote_character = FF_USA_path"+(i+1)+"_leader"),"candidate focus");
            Check(!blocks[graph.FindLastIndex(s=>s.Group==0)].Contains("set_politics")&&blocks[0].Contains("unlock_decision_tooltip"),"no duplicate power switch");
            p.Mechanics.Disabled=true;
            Check(Decisions.Export(p).Count==0&&Decisions.Localization(p)==""&&Decisions.Tooltip(p,0)==""&&p.Mechanics.Items.Count==3,"disable without loss");
            p.Mechanics.Disabled=false;
            Check(Influence.Describe(p.Nodes.First(f=>f.Influences.Count>0)).Contains("+10 ед."),"display units");
            string original=File.ReadAllText(dec);
            File.AppendAllText(dec,"# edit");
            Reject(()=>Install.Commit(root,old));Reject(()=>Install.RestoreAt(root));
            File.WriteAllText(dec,original,new UTF8Encoding(false));
            using(var held=File.Open(Path.Combine(root,Install.Owned[0]),FileMode.Open,FileAccess.Read,FileShare.Read))Reject(()=>Install.Commit(root,old));
            Check(File.Exists(dds)&&File.ReadAllText(dec)==original,"rollback optional files");
            Install.Commit(root,old);
            Check(!File.Exists(dds)&&!File.Exists(dec)&&!File.Exists(gfx),"obsolete file removal");
            p.Mechanics=new DecisionPack();p.Tag="GER";p.Chief=null;p.Party="Новый союз";
            var known=Decisions.Catalog("GER");
            if(known.ContainsKey("GER_mefo_bills_category")&&known.ContainsKey("GER_cancel_mefos")){
                var hide=new MechanicOptions{Tag="GER",Hide=true};
                hide.Allowed.Add("GER_mefo_bills_category");hide.Allowed.Add("GER_cancel_mefos");
                Reject(()=>Mechanics.Accept(p,hide,new Map{{"Hidden",new object[]{3}}}));
                Reject(()=>Mechanics.Accept(p,hide,new Map{{"Hidden",new object[]{1,1}}}));
                Mechanics.Accept(p,hide,new Map{{"Hidden",new object[]{1,2}}});
                var paths=Decisions.Export(p).Keys.ToArray();
                Check(paths.Length==2,"category and choice patch");
                Install.Commit(root,p);
                Check(paths.All(path=>File.ReadAllText(Path.Combine(root,path)).Contains("NOT = { tag = GER }")),"country filter");
                string saved=Install.RestoreAt(root);
                Check(Plan.Load(saved).Mechanics.Hidden.Count==2&&!paths.Any(path=>File.Exists(Path.Combine(root,path))),"restore hidden files");
                string foreign=Path.Combine(root,paths[0]);File.WriteAllText(foreign,"# user");
                Reject(()=>Install.Commit(root,p));
                Check(File.ReadAllText(foreign)=="# user","preserve other mods");
            }
            Console.WriteLine("0.4.2 generation, leadership, portraits, decisions, scoped exclusions, install and rollback OK");
        }
    }
}
