using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Forge {
    internal static class Release43Tests {
        const string Model="google/gemini-3.7-flash";
        static void Check(bool ok,string message){
            if(!ok)throw new Exception("0.4.3 "+message);
        }
        static void Reject(Action action){
            try{action();}catch(InvalidDataException){return;}catch(IOException){return;}
            throw new Exception("0.4.3 failed to reject invalid data");
        }
        static bool Clean(string value){
            return !Regex.IsMatch(value,@"[А-Яа-яЁё\u00ab\u00bb\u2013\u2014]|<<|>>");
        }
        sealed class Mock:HttpMessageHandler {
            public int Calls;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
                var text=await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                var body=(Map)Plan.Json().DeserializeObject(text);
                foreach(Map m in (object[])body["messages"])Check(Clean((string)m["content"]),"mixed English request");
                object answer;
                if(++Calls==1){
                    Check(body.ContainsKey("plugins"),"optional research");
                    answer=new{Name="",Appearance="",Bio="",Context="Regional water projects. /leader Intruder"};
                }else if(Calls==2){
                    Check(text.Contains("LeaderName")&&!text.Contains("scenario_decisions"),"tree schema");
                    answer=new{Title="\u00abThe vote\u00bb \u2014 1936",Outcomes=new[]{
                        new {Regime="democratic",NewName="Union",Party="Assembly",LeaderName="Unknown Official"},
                        new {Regime="democratic",NewName="Union",Party="Assembly",LeaderName="Unknown Official"}},
                        Nodes=Enumerable.Range(1,26).Select(i=>new{Id=i,Name="Proposal "+i,Desc="A <<local>> vote.",Days=35,Reward="mandate"}).ToArray()};
                }else{
                    Check(Calls==3&&text.Contains("scenario_decisions"),"English decisions");
                    answer=new{Title="Workshop",Items=new[]{
                        new{Title="Open the council",Desc="Call a vote.",Effect="stability",Power=25,Requires=0,Unlock=0,Cooldown=0},
                        new{Title="Army drills",Desc="Joint training.",Effect="training",Power=45,Requires=1,Unlock=1,Cooldown=60},
                        new{Title="Local guard",Desc="Volunteers assemble.",Effect="army",Power=40,Requires=2,Unlock=0,Cooldown=0}}};
                }
                var response=new{choices=new[]{new{message=new{content=Plan.Json().Serialize(answer)},finish_reason="stop"}},usage=new{prompt_tokens=900,completion_tokens=300,cost=.003m}};
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Plan.Json().Serialize(response),Encoding.UTF8,"application/json")};
            }
        }
        public static void Run(string spool){
            var original=Countries.Game;
            try{
                Lang.Test(true);
                string request="/leader Grace Holloway from Harbor Winter\n/leader 2 Simone Lee\nTwo electoral paths";
                var entries=LeaderCommand.Read(request,2);
                Check(entries.Count==2&&entries[0].Source=="Harbor Winter"&&entries[0].Name=="Grace Holloway"&&entries[1].PathIndex==1,"name parsing");
                Check(LeaderCommand.Read("/leader 2 Anne Li /war SOV",2).Single().Name=="Anne Li","separate commands");
                Reject(()=>LeaderCommand.Read("/leader",2));
                Reject(()=>LeaderCommand.Read("/leader 3 Anne Li",2));
                Reject(()=>LeaderCommand.Read("/leader Mary\n/leader Anne",2));
                Reject(()=>MapColors.Check("#987GGG"));
                Check(Clean(Ai.Request(0,"test","USA","Local elections",4)),"English classic prompt");
                var w=new Writer{LeaderOn=true,WebOn=true,PortraitOn=true};
                var options=new MechanicOptions{Create=true,Chain=true};
                var bill=new Billing{Limit=2m};
                var mock=new Mock();
                var p=w.Generate(2,Model,"synthetic-key","USA",request,26,2,9,CancellationToken.None,bill,null,mock,options).GetAwaiter().GetResult();
                Check(p.Mechanics.Items.Count==3&&p.English&&p.Shape==1&&Clean(p.Title),"new project "+w.Warning+" "+p.Title);
                Check(p.LeaderName(0)=="Grace Holloway"&&p.LeaderName(1)=="Simone Lee","exact leader names");
                Check(mock.Calls==3&&w.Calls(26,2,2,Model,options,request)==3&&bill.Reserved==0m,"no paid portrait or random leader for named path");
                string root=Path.Combine(spool,"isolated043");
                Directory.CreateDirectory(root);
                File.WriteAllText(Path.Combine(root,"descriptor.mod"),"name=\""+Install.Name+"\"\n");
                var photos=Path.Combine(spool,"portraits");
                Directory.CreateDirectory(photos);
                using(var b=new Bitmap(320,300)){
                    using(var g=Graphics.FromImage(b))g.Clear(Color.DarkBlue);
                    b.Save(Path.Combine(photos,"Grace Holloway.jpg"),ImageFormat.Jpeg);
                }
                Check(Portraits.Load(p,photos)==1&&p.Chief.HasImage&&Portraits.Load(p,photos)==0&&Portraits.Summary(p).Contains("Simone Lee"),"match photo and report missing portraits");
                Countries.Game=Path.Combine(spool,"game043");
                var originalColor=Path.Combine(Countries.Game,MapColors.Relative);
                Directory.CreateDirectory(Path.GetDirectoryName(originalColor));
                File.WriteAllText(originalColor,"# existing colors\n");
                MapColors.Assign(p);
                Check(p.MapColor(0)!=""&&p.MapColor(1)!=""&&p.MapColor(0)!=p.MapColor(1),"different defaults");
                p.SetMapColor(1,"#1122ff");
                string ru=Path.Combine(root,Install.Owned[1]),en=Path.Combine(root,Install.Owned[2]);
                string map=Path.Combine(root,MapColors.Relative);
                var legacy=Demo.Soviet();
                Install.Commit(root,legacy);
                Check(File.Exists(ru)&&File.Exists(en),"legacy localization");
                legacy.Language="russian";
                legacy.Shape=1;
                Install.Commit(root,legacy);
                Check(File.Exists(ru)&&!File.Exists(en)&&File.ReadAllText(ru).StartsWith("l_russian:"),"Russian export in English UI");
                int first=Transitions.Index(legacy);
                Check(first<legacy.N()-1&&Regex.Split(File.ReadAllText(Path.Combine(root,Install.Owned[0])),@"(?m)^\s*focus\s*=\s*\{")[first+1].Contains("set_politics"),"early classic transition");
                Lang.Test(false);
                Install.Commit(root,p);
                Check(File.Exists(en)&&!File.Exists(ru)&&File.ReadAllText(en).StartsWith("l_english:")&&Clean(File.ReadAllText(en)),"English localization in Russian UI");
                Check(File.Exists(Path.Combine(root,Leader.Portrait(1)))&&File.ReadAllText(Path.Combine(root,Leader.CharacterFile)).Contains(Leader.Sprite(1)),"character uses DDS");
                Check(File.ReadAllText(map).StartsWith("# existing colors")&&File.ReadAllText(map).Contains("FF_USA_path2_state = { color = rgb { 17 34 255 }")&&File.ReadAllText(originalColor)=="# existing colors\n","color override only");
                string tree=File.ReadAllText(Path.Combine(root,Install.Owned[0]));
                var blocks=Regex.Split(tree,@"(?m)^\s*focus\s*=\s*\{").Skip(1).ToList();
                var graph=p.LayoutInfo();
                var choices=Layout.Choices(graph);
                for(int j=0;j<2;j++){
                    string key="FF_USA_path"+(j+1);
                    Check(blocks[choices[j]].Contains("promote_character = "+key+"_leader")&&blocks[choices[j]].Contains("set_cosmetic_tag = "+key+"_state"),"leader and color on same choice");
                }
                Check(!blocks[graph.FindLastIndex(s=>s.Group==0)].Contains("set_politics"),"no forced final");
                byte[] originalBytes=File.ReadAllBytes(map);
                File.AppendAllText(map,"# manual edit");
                Reject(()=>Install.RestoreAt(root));
                File.WriteAllBytes(map,originalBytes);
                File.Move(en,en+".held");
                Reject(()=>Install.RestoreAt(root));
                File.Move(en+".held",en);
                var history=Install.RestoreAt(root);
                Check(File.Exists(history)&&Path.GetFileName(history)=="project.json"&&!File.Exists(map)&&!File.Exists(en)&&!File.Exists(ru)&&!File.Exists(Path.Combine(root,Leader.Portrait(1))),"restore single-language with color and portrait");
                Console.WriteLine("0.4.3 selected language, directives, photos, map colors, early transitions, install and recovery OK");
            }finally{Countries.Game=original;Lang.Test(false);}
        }
    }
}
