using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
namespace Forge {
    internal static class Transitions {
        public static int Single(int politicalCount){
            return Math.Max(0,(politicalCount-1)/3);
        }
        public static int Index(Plan p){
            var graph=p.LayoutInfo();
            if(p.Paths>0)return Layout.Choices(graph)[0];
            int n=graph==null?p.N():graph.FindLastIndex(s=>s.Group==0)+1;
            return p.Shape==1?Single(n):n-1;
        }
        public static string Gate(Plan p){
            var ids=p.Paths>0?Layout.Choices(p.LayoutInfo()):new List<int>{Index(p)};
            return "OR = { "+string.Join(" ",ids.Select(i=>"has_completed_focus = FF_"+p.Tag+"_"+(i+1).ToString("D2",CultureInfo.InvariantCulture)))+" }";
        }
    }
}
