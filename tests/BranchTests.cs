using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Forge {
    internal static class BranchTests {
        static void Check(bool success,string msg){if(!success)throw new Exception("Branch export: "+msg);}
        public static Plan Sample(int paths,int seed,int n){
            var p=ExampleGraph.Soviet();p.Paths=paths;p.Seed=seed;
            if(paths==3)p.Alternatives.Add(new Outcome{Regime="communism",NewName="Союз республик",Party="Советы"});
            var ids=Extras.Rewards.Keys.ToArray();
            while(p.Nodes.Count<6*n){int i=p.Nodes.Count;p.Nodes.Add(new Focus{Name="Тест "+i,Desc="Проверка результата сборки",Days=35,Reward=ids[i%ids.Length]});}
            p.Check();return p;
        }
        public static void Run(string spool){
            int runs=0;
            foreach(int k in new[]{2,3})foreach(int n in new[]{6,7,8,9,10})foreach(int seed in new[]{0,7,135,9999}){
                var p=Sample(k,seed,n);
                string folder=Path.Combine(spool,"separate-"+k+"-"+n+"-"+seed);
                ModWriter.Write(folder,p);
                var graph=p.LayoutInfo();
                string txt=File.ReadAllText(Path.Combine(folder,@"common\national_focus\ff_SOV.txt"));
                string loc=File.ReadAllText(Path.Combine(folder,@"localisation\russian\ff_SOV_l_russian.yml"));
                Check(!txt.Contains("@ID@")&&txt.Count(c=>c=='{')==txt.Count(c=>c=='}'),"syntax");
                var blocks=Regex.Split(txt,@"(?m)^\s*focus\s*=\s*\{").Skip(1).ToList();
                Check(blocks.Count==n*6,"node count");Check(blocks.Count(b=>!b.Contains("prerequisite ="))==6,"roots");
                Func<int,string> id=i=>"FF_SOV_"+(i+1).ToString("00");
                Func<List<int>,string> refs=items=>String.Join(" ",items.Select(i=>"focus = "+id(i)));
                for(int i=0;i<graph.Count;i++){
                    var q=graph[i];var node=blocks[i];
                    Check(node.Contains("id = "+id(i))&&loc.Contains(" "+id(i)+":0 "),"localisation");
                    Check(node.Contains("x = "+q.X+"\r\n")&&node.Contains("y = "+q.Y+"\r\n"),"position");
                    foreach(int required in q.All)Check(node.Contains("prerequisite = { focus = "+id(required)+" }"),"all");
                    if(q.Any.Count>0)Check(node.Contains("prerequisite = { "+refs(q.Any)+" }"),"any");
                    if(q.Excludes.Count>0)Check(node.Contains("mutually_exclusive = { "+refs(q.Excludes)+" }"),"mutually exclusive");
                    Check(Regex.Matches(node,"prerequisite =").Count==q.All.Count+(q.Any.Count>0?1:0),"unexpected predicate");
                }
                int end=graph.FindLastIndex(a=>a.Group==0);
                foreach(int choice in Layout.Choices(graph))Check(blocks[end].Contains("has_completed_focus = "+id(choice)+" }"),"path trigger");
                Check(Regex.Matches(blocks[end],"set_politics =").Count==k,"political outcomes");
                Check(Regex.Matches(loc,@"(?m)^ \w+_party:0 ").Count==k,"party localisations");
                Check(blocks[graph.FindLastIndex(a=>a.Group==2)].Contains("FF_SOV_industry_tt"),"industry");
                Check(blocks[graph.FindLastIndex(a=>a.Group==3)].Contains("FF_SOV_army_tt"),"army");
                runs++;
            }
            var root=Path.Combine(spool,"switch-modes");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root,"descriptor.mod"),"name=\""+Install.Name+"\"");
            Install.Commit(root,Demo.Soviet());
            var selected=Sample(3,405,10);Install.Commit(root,selected);
            var active=Plan.Load(Path.Combine(root,Install.Owned[3]));
            Check(active.Paths==3&&active.Seed==405&&active.Alternatives.Count==2,"reload routes");
            var archive=Install.RestoreAt(root);
            Check(Plan.Load(archive).Nodes.Count==60,"restore to vanilla");
            Install.Commit(root,Demo.Soviet());
            Check(Plan.Load(Path.Combine(root,Install.Owned[3])).Paths==0,"switch to classic");
            Console.WriteLine("Passed "+runs+" branch exports, all path references and classic/branch/restore round-trip.");
        }
    }
}
