using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
namespace Forge {
    internal static class BookmarkTests {
        static void Check(bool success,string message){
            if(!success)throw new Exception("0.5.2 country card - "+message);
        }
        static void Reject(Action work){
            try{work();}catch(InvalidDataException){return;}catch(IOException){return;}
            throw new Exception("Invalid country card operation allowed");
        }
        public static void Run(string spool){
            string original=Countries.Game;
            try{
                var plan=new Plan{Language="english",Shape=1,Flexible=true,Tag="GER",Title="Dockworkers",Regime="democratic",Paths=2};
                plan.Alternatives.Add(new Outcome{Regime="neutrality"});
                string[] types={"crisis","rally","industry","army","navy"};
                for(int i=0;i<5;i++)plan.Nodes.Add(new Focus{Name="Charter "+i,Desc="A new beginning.",Days=35,Reward=types[i]});
                plan.Check();IconPicker.Assign(plan);
                Check(Bookmarks.Auto(plan).SequenceEqual(new[]{1,2,3}),"crisis and two political routes");
                var classic=Demo.Soviet();classic.Shape=1;
                Check(Bookmarks.Auto(classic).Length==3&&Bookmarks.Auto(classic)[0]==Transitions.Index(classic)+1,"classic route");
                var small=new Plan{Flexible=true,Shape=1,Tag="GER",Regime="keep",Title="One path",Nodes=plan.Nodes};
                small.Check();Check(Bookmarks.Auto(small).Distinct().Count()==3,"short classic");
                foreach(var f in plan.Nodes)f.Icon=plan.Nodes[0].Icon;
                Check(Bookmarks.Auto(plan).Distinct().Count()==3,"identical icons still select different focuses");
                foreach(var ids in new[]{new[]{1,1,3},new[]{2,3},new[]{-1,2,3},new[]{2,4,6}}){
                    plan.PreviewIds=ids.ToList();Reject(()=>plan.Check());
                }
                plan.PreviewIds=new List<int>{5,1,4};plan.Check();
                Countries.Game=Path.Combine(spool,"bookmark-game");
                string root=Path.Combine(spool,"cards");
                Directory.CreateDirectory(root);
                File.WriteAllText(Path.Combine(root,"descriptor.mod"),"name=\""+Install.Name+"\"\n");
                string input=Path.Combine(Countries.Game,BookmarkFile.Relative),dest=Path.Combine(root,BookmarkFile.Relative);
                Check(Bookmarks.Status(plan)!="","missing scenario warning");
                Install.Commit(root,plan);
                Check(!File.Exists(dest),"missing scenario is optional");
                Directory.CreateDirectory(Path.GetDirectoryName(input));
                const string src="bookmarks = { bookmark = { date = 1936.1.1.12 GER = { focuses = { old1 old2 old3 } } FRA = { focuses = { x y z } } } }";
                File.WriteAllText(input,src,new UTF8Encoding(true));
                Check(Bookmarks.Status(plan)=="","source available");
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllText(dest,"user edit");
                Reject(()=>Install.Commit(root,plan));
                Check(File.ReadAllText(dest)=="user edit","unowned override preserved");
                File.Move(dest,dest+".aside");
                Install.Commit(root,plan);
                Check(File.ReadAllText(dest)==src.Replace("old1 old2 old3","FF_GER_05 FF_GER_01 FF_GER_04"),"manual order");
                Check(File.ReadAllText(input)==src,"base game intact");
                string installed=Path.Combine(root,Install.Owned[0]);
                var tree=File.ReadAllBytes(installed);
                var stored=Plan.Load(Path.Combine(root,Install.Owned[3]));
                Check(stored.PreviewIds.SequenceEqual(plan.PreviewIds),"project roundtrip");
                byte[] originalBytes=File.ReadAllBytes(dest);
                File.AppendAllText(dest,"# custom changes");
                Reject(()=>Install.RestoreAt(root));Reject(()=>Install.Commit(root,plan));
                Check(File.ReadAllText(dest).EndsWith("# custom changes"),"manual edit retained");
                File.WriteAllBytes(dest,originalBytes);
                plan.PreviewDisabled=true;Install.Commit(root,plan);
                Check(!File.Exists(dest)&&File.ReadAllBytes(installed).SequenceEqual(tree),"opt-out only removes card");
                plan.PreviewDisabled=false;plan.PreviewIds.Clear();
                Install.Commit(root,plan);
                Check(File.ReadAllText(dest).Contains("FF_GER_01 FF_GER_02 FF_GER_03"),"auto re-enabled");
                var archive=Install.RestoreAt(root);
                Check(!File.Exists(dest)&&File.Exists(Path.Combine(Path.GetDirectoryName(archive),Path.GetFileName(dest)+".bak")),"card archived");
                Check(File.ReadAllText(dest+".aside")=="user edit","another file left alone");
                Check(Bookmarks.Status(classic)!="","no country entry warning");
                Install.Commit(root,classic);
                Check(!File.Exists(dest),"no card for an absent tag");
                Install.RestoreAt(root);
                Console.WriteLine("0.5.2 card preview, order, legacy cases, missing country, archive and edit protection OK");
            }finally{Countries.Game=original;}
        }
    }
}
