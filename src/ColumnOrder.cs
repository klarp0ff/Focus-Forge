using System;
using System.Collections.Generic;

namespace Forge {
    // The logical group and node IDs are part of saved projects and AI responses.
    // Reorder only the physical columns shared by the preview and the game.
    internal static class ColumnOrder {
        public static readonly int[] Multi={2,3,4,5,0,1};
        public static readonly int[] Classic={0,1,2,3,4,5};
        static readonly string[] Russian={"Внутренняя политика","Внешняя политика","Промышленность","Армия","Авиация","Флот"};
        static readonly string[] English={"Domestic policy","Foreign policy","Industry","Army","Air force","Navy"};
        public static string[] Names{get{return Lang.En?English:Russian;}}
        public static int Slot(int group){return (group+4)%6;}
        public static int Left(int group,int extra){return Slot(group)*7+(group==1?extra:0);}
        public static List<Spot> Apply(Plan p,List<Spot> graph){
            if(p.Paths==0||graph==null||graph.Count==0||graph[graph.Count-1].Group==0)return graph;
            int extra=2*Math.Max(0,p.Paths-3);
            foreach(var s in graph){
                int previous=s.Group*7+(s.Group==0?0:extra);
                s.X+=Left(s.Group,extra)-previous;
            }
            return graph;
        }
    }
}
