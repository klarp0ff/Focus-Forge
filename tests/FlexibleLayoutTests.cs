using System;
using System.Linq;
using System.Collections.Generic;

namespace Forge {
    internal static class FlexibleLayoutTests {
        static void Check(bool ok,string field){if(!ok)throw new Exception("Flexible layout failed: "+field);}
        static void Reject(int total,int paths,int seed){
            try{FlexibleLayout.Build(total,paths,seed);}catch(ArgumentOutOfRangeException){return;}
            throw new Exception("Unexpected acceptance of invalid graph parameters.");
        }
        static void Inspect(int total,int paths,int seed){
            List<Spot> list=FlexibleLayout.Build(total,paths,seed);
            Check(list.Count==total,"requested count");
            int widthExtra=Math.Max(0,paths-3),last=-1,groups=0,roots=0;
            int finale=list.FindLastIndex(s=>s.Group==0);
            var choices=Layout.Choices(list);
            Check(choices.Count==paths,"path count");
            var f=new List<int>();var m=new List<int>();
            var occupied=new HashSet<long>();
            for(int i=0;i<total;i++){
                Spot s=list[i];
                Check(s.Role!=null && s.Role.Length>0 && s.Role.Length<256,"role");
                int centre=2+7*s.Group+(s.Group==0?widthExtra:2*widthExtra);
                Check(Math.Abs(centre-s.X)<=(s.Group==0?widthExtra+2:2) && s.Y>=0,"board");
                long pos=((long)s.Y<<32)+s.X;
                Check(!occupied.Contains(pos-1) && !occupied.Contains(pos+1) && occupied.Add(pos),"spacing");
                bool first=s.Group!=last;
                if(first){Check(s.Group==groups++,"contiguous groups");last=s.Group;}
                else Check(s.Y>=list[i-1].Y,"level order");
                if(s.All.Count+s.Any.Count==0){roots++;Check(first && s.Y==0,"root");}
                foreach(int j in s.All.Concat(s.Any)){
                    Check(j>=0 && j<i && list[j].Y<s.Y && s.Y-list[j].Y<=2,"parent index and depth");
                    if(paths==0)Check(j==(first?finale:i-1),"legacy order");
                    else Check(list[j].Group==s.Group,"separate branches");
                }
                if(s.Excludes.Count>0){
                    Check(s.Group==0 || s.Group==1 || s.Group==5,"unexpected rivalry");
                    if(s.Group==1)f.Add(i);if(s.Group==5)m.Add(i);
                    Check(s.Excludes.Count==(s.Group==0?paths-1:1),"full rivalry");
                    foreach(int j in s.Excludes)Check(j!=i && list[j].Group==s.Group &&
                        list[j].Y==s.Y && list[j].Excludes.Contains(i),"symmetric rivalry");
                }
            }
            int groupCount=(paths==0?total==5:total-paths<7)?1:6;
            Check(groups==groupCount && roots==(paths==0?1:groups),"group and root count");
            if(paths==0)return;
            Check(list[finale].Any.Count==paths && list[finale].Excludes.Count==0,"political OR");
            if(f.Count==0)f.Add(-1); if(m.Count==0)m.Add(-1);
            var seen=new bool[total];
            foreach(int route in choices)foreach(int foreign in f)foreach(int navy in m){
                var done=new bool[total];
                for(int i=0;i<total;i++){
                    var s=list[i];
                    if(s.Excludes.Count>0 && i!=route && i!=foreign && i!=navy)continue;
                    if(s.All.Exists(j=>!done[j]) || s.Any.Count>0 && !s.Any.Exists(j=>done[j]))continue;
                    done[i]=true;seen[i]=true;
                }
                Check(done[finale] && done[route] && list[finale].Any.Count(j=>done[j])==1,"unique political result");
            }
            Check(seen.All(ok=>ok),"dead focus");
        }
        public static void Run(){
            Reject(4,2,0);Reject(10,9,0);Reject(10,1,1);Reject(20,-1,2);Reject(36,4,-1);Reject(36,5,10000);
            int checks=0;
            for(int n=5;n<=110;n++)foreach(int paths in new[]{0,2,3,4,5,6,7,8,11,16}){
                if(paths>n-2)continue;
                Inspect(n,paths,(n*117+paths)%10000);checks++;
            }
            foreach(int n in new[]{11,36,49,60,101,227}){Inspect(n,n-2,9999);checks++;}
            Inspect(10005,0,9);Inspect(3001,8,0);Inspect(10005,3,9999);
            var a=FlexibleLayout.Build(60,2,0);var b=FlexibleLayout.Build(60,8,0);
            for(int i=0;i<a.Count;i++)if(a[i].Group>0)
                Check(a[i].X+10==b[i].X && a[i].Y==b[i].Y && a[i].Role==b[i].Role &&
                    a[i].All.SequenceEqual(b[i].All) && a[i].Any.SequenceEqual(b[i].Any) &&
                    a[i].Excludes.SequenceEqual(b[i].Excludes),"unrelated branches changed");
            Console.WriteLine("Flexible layouts: "+(checks+3)+" sizes and route configurations OK");
        }
    }
}
