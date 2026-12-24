using System;
using System.Collections.Generic;
using System.Linq;

namespace Forge {
    internal static class LayoutTests {
        static void Check(bool ok,string field){
            if(!ok)throw new Exception("Layout check failed: "+field);
        }
        static void Invalid(int n,int p,int seed){
            try{Layout.Build(n,p,seed);}catch(ArgumentOutOfRangeException){return;}
            throw new Exception("Invalid layout arguments accepted");
        }
        static int Side(Spot a,Spot b,Spot c){
            return (b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
        }
        static bool Same(Spot a,Spot b){
            return a.Group==b.Group && a.X==b.X && a.Y==b.Y && a.Role==b.Role &&
                a.All.SequenceEqual(b.All) && a.Any.SequenceEqual(b.Any) && a.Excludes.SequenceEqual(b.Excludes);
        }
        static void Inspect(List<Spot> list,int n,int paths){
            Check(list.Count==6*n,"count");
            var choices=Layout.Choices(list);
            Check(choices.Count==paths && choices.SequenceEqual(choices.OrderBy(i=>i)),"choices");
            int prev=-1;
            var edges=new List<Tuple<int,int>>();
            var seen=new HashSet<int>();
            for(int i=0;i<list.Count;i++){
                var s=list[i];
                Check(s.Group>=prev && s.Group<6 && s.Group>=0,"group order");
                Check(s.X>=0 && s.X<=42 && s.Y>=0 && !String.IsNullOrWhiteSpace(s.Role),"position or role");
                Check(s.All!=null && s.Any!=null && s.Excludes!=null,"missing lists");
                bool root=s.Group!=prev;
                Check((s.All.Count+s.Any.Count==0)==root && (s.Y==0)==root,"one root per block");
                prev=s.Group;
                Check(s.Any.Count!=1 && (s.Any.Count==0 || s.All.Count==0),"OR grouping");
                var parents=s.All.Concat(s.Any).ToArray();
                Check(parents.Distinct().Count()==parents.Length,"duplicate parent");
                foreach(int j in parents){
                    Check(j>=0 && j<i && list[j].Group==s.Group && list[j].Y<s.Y,"acyclic local dependency");
                    edges.Add(Tuple.Create(j,i));
                }
                Check(s.Excludes.Distinct().Count()==s.Excludes.Count,"duplicate exclusions");
                foreach(int j in s.Excludes){
                    Check(j>=0 && j<list.Count && j!=i && list[j].Group==s.Group &&
                        list[j].Excludes.Contains(i) && list[j].All.SequenceEqual(s.All) &&
                        list[j].Y==s.Y,"symmetric siblings");
                }
                for(int j=0;j<i;j++)
                    if(s.Y==list[j].Y)Check(Math.Abs(s.X-list[j].X)>=2,"overlap");
            }
            Check(list.Select(s=>s.Group).Distinct().Count()==6,"six groups");
            var groups=list.GroupBy(s=>s.Group).ToList();
            Check(groups.Select(g=>g.Count()).Distinct().Count()>=3,"sizes");
            Check(groups.Select(g=>g.Max(s=>s.Y)).Distinct().Count()>=2,"depths");
            Check(groups.Select(g=>g.Max(s=>s.X)-g.Min(s=>s.X)).Distinct().Count()>=2,"widths");
            Check(list.Any(s=>s.All.Count>1) && list.Any(s=>s.Any.Count>1),"joins");
            foreach(var group in groups){
                Check(group.Any(s=>s.Any.Count+s.All.Count>1),"join inside each group");
                int count=group.Count(s=>s.Excludes.Count>0);
                Check(count==(group.Key==0?paths:group.Key==1 || group.Key==5?2:0),"choice counts");
            }
            foreach(var edge in edges){
                Spot a=list[edge.Item1],b=list[edge.Item2];
                foreach(var c in list)
                    if(c.Group==a.Group && c.Y>a.Y && c.Y<b.Y)
                        Check(Side(a,b,c)!=0,"edge runs through a node");
                foreach(var other in edges){
                    Spot c=list[other.Item1],d=list[other.Item2];
                    if(c.Group!=a.Group)continue;
                    Check(Side(a,b,c)*Side(a,b,d)>=0 || Side(c,d,a)*Side(c,d,b)>=0,"crossing edges");
                }
            }
            var foreign=list.FindAll(s=>s.Group==1 && s.Excludes.Count>0);
            var navy=list.FindAll(s=>s.Group==5 && s.Excludes.Count>0);
            int finale=list.FindLastIndex(s=>s.Group==0);
            Check(list[finale].Any.Count==paths && list[finale].Excludes.Count==0,"political finale");
            foreach(int p in choices){
                Check(list[p].Excludes.Count==paths-1,"fully exclusive political paths");
                foreach(var f in foreign)foreach(var m in navy){
                    // Visit every possible joint choice in topological order, saturating unlocked nodes.
                    bool[] done=new bool[list.Count];
                    for(int i=0;i<list.Count;i++){
                        var s=list[i];
                        if(s.Excludes.Count>0 && i!=p && s!=f && s!=m)continue;
                        if(s.Excludes.Any(j=>done[j]) || s.All.Any(j=>!done[j]) ||
                            (s.Any.Count>0 && !s.Any.Any(j=>done[j])))continue;
                        done[i]=true;
                        seen.Add(i);
                    }
                    Check(done[p] && done[finale] && done[list.IndexOf(f)] && done[list.IndexOf(m)],"reachable choice and finale");
                    Check(list[finale].Any.Count(i=>done[i])==1,"one eligible political route");
                    for(int g=1;g<6;g++)Check(done[list.FindLastIndex(s=>s.Group==g)],"branch end reachable");
                }
            }
            Check(seen.Count==list.Count,"no dead focuses");
        }
        public static void Run(){
            Invalid(5,2,0); Invalid(11,2,0); Invalid(6,1,0); Invalid(6,4,0); Invalid(6,2,-1); Invalid(6,2,10000);
            int tested=0;
            for(int n=6;n<=10;n++){
                foreach(int seed in Enumerable.Range(0,64).Concat(new[]{127,256,1024,6543,9999})){
                    var a=Layout.Build(n,2,seed);var b=Layout.Build(n,3,seed);
                    Inspect(a,n,2); Inspect(b,n,3); tested+=2;
                    var repeat=Layout.Build(n,2,seed);
                    for(int i=0;i<a.Count;i++){
                        Check(Same(a[i],repeat[i]),"repeatability");
                        if(a[i].Group!=0)Check(Same(a[i],b[i]),"nonpolitical branch depends on path count");
                    }
                }
                var plain=Layout.Build(n,2,0);var changed=Layout.Build(n,2,1);
                Check(plain.Where((s,i)=>!Same(s,changed[i])).Any(),"seed has no effect");
            }
            Console.WriteLine("Layout: "+tested+" trees, all political, foreign and naval route combinations OK");
        }
    }
}
