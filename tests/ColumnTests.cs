using System;
using System.Linq;
using System.Collections.Generic;
namespace Forge {
    internal static class ColumnTests {
        public static void Run(){
            foreach(var paths in new[]{2,3,4,10,40}){
                foreach(int n in new[]{paths+2<5?5:paths+2,paths+7,80}){
                    var p=new Plan{Flexible=true,Paths=paths,Seed=7746};
                    for(int i=0;i<n;i++)p.Nodes.Add(new Focus());
                    Check(p,FlexibleLayout.Build(n,paths,p.Seed));
                }
            }
            var legacy=ExampleGraph.Soviet();
            Check(legacy,Layout.Build(legacy.N(),legacy.Paths,legacy.Seed));
            Console.WriteLine("0.4.2 columns checked in saved and flexible scenarios");
        }
        static void Check(Plan p,List<Spot> orig){
            var graph=p.LayoutInfo();
            if(graph.Count!=orig.Count)throw new Exception("Layout count");
            for(int i=0;i<graph.Count;i++){
                var a=orig[i];var b=graph[i];
                if(a.Group!=b.Group||a.Y!=b.Y||a.Role!=b.Role||!a.All.SequenceEqual(b.All)||!a.Any.SequenceEqual(b.Any)||!a.Excludes.SequenceEqual(b.Excludes))throw new Exception("Logical data changed");
                if(graph.Last().Group==0 && a.X!=b.X)throw new Exception("Single branch shifted");
            }
            int right=-2;
            if(graph.Last().Group==0)return;
            foreach(int id in new[]{2,3,4,5,0,1}){
                var nodes=graph.Where(a=>a.Group==id);
                if(nodes.Min(a=>a.X)<right+2)throw new Exception("Overlapping columns");
                if(nodes.First().X!=ColumnOrder.Left(id,2*Math.Max(0,p.Paths-3))+2+(id==0?Math.Max(0,p.Paths-3):0))throw new Exception("Misaligned root");
                right=nodes.Max(a=>a.X);
            }
        }
    }
}
