using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Linq;
using System.Collections.Generic;
namespace Forge {
    internal class TreeViewport:Panel{
        protected override Point ScrollToControl(Control activeControl){return DisplayRectangle.Location;}
    }
    internal partial class Board {
        public List<Spot> Graph;
        int cell=72;
        const int Pitch=100;
        // Flexible trees use the panel's real scrollbar range, but the child
        // control and its double buffer never exceed the visible client area.
        bool virtualTree,pinning,centerPending;
        Plan cachedPlan;
        int cachedCount,cachedPaths,cachedSeed,cachedShape,groups,origin,extraColumns;
        readonly int[] starts=new int[7];
        readonly int[] columnStarts=new int[6], columnWidths=new int[6];
        bool Organic{get{return Plan!=null && Plan.Shape==1 && Plan.Paths>0;}}
        long worldWidth,worldHeight;
        const int MaxExtent=1500000000;

        void PrepareGraph(Panel host){
            bool use=Plan!=null && (Plan.Flexible || Organic);
            if(use && virtualTree && cachedPlan==Plan && cachedCount==Plan.Nodes.Count &&
               cachedPaths==Plan.Paths && cachedSeed==Plan.Seed && cachedShape==Plan.Shape)return;
            if(virtualTree){
                host.AutoScrollPosition=Point.Empty;
                virtualTree=false;
                host.AutoScrollMinSize=Size.Empty;
                Location=Point.Empty;
            }
            hover=-1;
            Graph=Plan==null?null:Plan.LayoutInfo();
            virtualTree=use;
            centerPending=use;
            cachedPlan=use?Plan:null;
            if(!use)return;
            cachedCount=Graph.Count;cachedPaths=Plan.Paths;cachedSeed=Plan.Seed;cachedShape=Plan.Shape;
            groups=Graph[Graph.Count-1].Group+1;
            extraColumns=2*Math.Max(0,Plan.Paths-3);
            int index=0,rows=0;
            for(int i=0;i<groups;i++){
                starts[i]=index;
                int min=Graph[index].X,max=min;
                while(index<Graph.Count&&Graph[index].Group==i){
                    min=Math.Min(min,Graph[index].X);max=Math.Max(max,Graph[index].X);
                    index++;
                }
                columnStarts[i]=min;
                columnWidths[i]=max-min+3;
                rows=Math.Max(rows,Graph[index-1].Y+1);
            }
            starts[groups]=index;
            worldHeight=48L+(long)rows*Pitch;
        }
        protected override void OnLocationChanged(EventArgs e){
            base.OnLocationChanged(e);
            if(!virtualTree||pinning||Parent==null)return;
            // ScrollableControl moves all its children, including on changes
            // made via AutoScrollPosition (which need not raise a Scroll event).
            pinning=true;
            try{
                if(Location!=Point.Empty)Location=Point.Empty;
                hover=-1;Invalidate();
            }finally{pinning=false;}
        }
        void VirtualSize(Panel host){
            int safeWidth=Math.Max(1,host.Width-SystemInformation.VerticalScrollBarWidth);
            cell=groups==1?Math.Max(65,Math.Min(102,safeWidth/(7+extraColumns))):
                Math.Max(65,Math.Min(88,(host.Width-18)/14));
            if(Plan.Paths==0 && groups>1)cell=Math.Max(78,Math.Min(98,safeWidth/8));
            worldWidth=(groups*7L+extraColumns)*cell;
            // The one-chain layout uses narrower panels to put more than one
            // department in view, without changing its dependencies or order.
            if(Plan.Paths==0 && groups>1)worldWidth=groups*3L*cell;
            if(Organic){
                cell=Math.Max(62,Math.Min(77,safeWidth/14));
                worldWidth=0;
                for(int j=0;j<groups;j++)worldWidth=Math.Max(worldWidth,(columnStarts[j]+(long)columnWidths[j])*cell);
            }
            Size=new Size(1,1);
            host.AutoScrollMinSize=new Size((int)Math.Min(MaxExtent,worldWidth),(int)Math.Min(MaxExtent,worldHeight));
            Size=host.ClientSize;
            Location=Point.Empty;
            origin=(int)Math.Max(0,(Width-worldWidth)/2);
            CenterFirst(host);
            Invalidate();
        }
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);
            if(virtualTree && centerPending && Parent is Panel)
                BeginInvoke((Action)delegate{if(!IsDisposed && virtualTree && Parent is Panel)CenterFirst((Panel)Parent);});
        }
        void CenterFirst(Panel host){
            if(!centerPending || !host.IsHandleCreated || Width<2)return;
            centerPending=false;
            if(groups==1 && (Organic||Plan.Paths>3) && GroupWidth(0)>Width)Jump(host,CenterX(Graph[0])-Width/2,0);
        }
        long GroupWidth(int group){
            if(Organic)return columnWidths[group]*(long)cell;
            return (Plan.Paths==0 && groups>1 ? 3L : group==0 ? 7L+extraColumns : 7L)*cell;
        }
        long GroupStart(int group){
            if(Organic)return origin+columnStarts[group]*(long)cell;
            return origin+(Plan.Paths==0||groups==1?group*GroupWidth(0):ColumnOrder.Left(group,extraColumns)*(long)cell);
        }
        long CenterX(Spot s){
            if(Plan.Paths==0)return GroupStart(s.Group)+GroupWidth(s.Group)/2;
            return origin+(long)s.X*cell+cell*3/2;
        }
        static int Local(long x){return (int)Math.Max(-30000L,Math.Min(30000L,x));}
        static long Logical(int offset,long full,int window){
            return full<=MaxExtent?offset:(long)Math.Round(offset*(double)(full-window)/(MaxExtent-window));
        }
        static int Physical(long offset,long full,int window){
            long clamped=Math.Max(0L,Math.Min(full-window,offset));
            return full<=MaxExtent?(int)clamped:(int)Math.Round(clamped*(double)(MaxExtent-window)/(full-window));
        }
        long ScrollX{get{return Logical(-((Panel)Parent).AutoScrollPosition.X,worldWidth,Width);}}
        long ScrollY{get{return Logical(-((Panel)Parent).AutoScrollPosition.Y,worldHeight,Height);}}
        void Jump(Panel host,long x,long y){
            host.AutoScrollPosition=new Point(Physical(x,worldWidth,Width),Physical(y,worldHeight,Height));
            Invalidate();
        }
        Rectangle VirtualBox(int i,long left,long top){
            var s=Graph[i];
            int half=Plan.Paths==0?cell+12:cell-8;
            return new Rectangle(Local(CenterX(s)-left)-half,Local(49+s.Y*(long)Pitch-top),2*half,Organic?76:81);
        }
        // Each group is contiguous and sorted by row. Binary search avoids
        // allocating an array of rectangles, including for very tall trees.
        int FirstInRow(int group,int y){
            int lo=starts[group],hi=starts[group+1];
            while(lo<hi){
                int mid=lo+(hi-lo)/2;
                if(Graph[mid].Y<y)lo=mid+1;else hi=mid;
            }
            return lo;
        }
        int HeaderAt(Point p){
            long left=ScrollX;
            for(int j=0;j<groups;j++){
                long x=left+p.X-GroupStart(j);
                if(x<4||x>=GroupWidth(j)-4)continue;
                if(p.Y>=8 && p.Y<=42)return j;
                if(p.Y>=48 && p.Y<=84 && Plan.Paths==0 && j>0 &&
                   (long)Graph[starts[j]].Y*Pitch-ScrollY>=Height)return j;
            }
            return -1;
        }
        int VirtualHit(Point p){
            if(p.Y<43)return -1;
            long left=ScrollX,top=ScrollY;
            int row=(int)((p.Y+top-49)/Pitch);
            for(int group=0;group<groups;group++){
                if(p.X+left<GroupStart(group)||p.X+left>=GroupStart(group)+GroupWidth(group))continue;
                for(int i=FirstInRow(group,row);i<starts[group+1]&&Graph[i].Y==row;i++)
                    if(VirtualBox(i,left,top).Contains(p))return i;
            }
            return -1;
        }
        void VirtualNavigate(KeyEventArgs e){
            if(Selected<0||Selected>=Graph.Count||Pick==null)return;
            var s=Graph[Selected];
            int group=s.Group,best=Selected;Keys k=e.KeyCode;
            if(k==Keys.Home||k==Keys.End){
                int targetGroup=e.Control && groups>1?(Plan.Paths==0?(k==Keys.Home?0:groups-1):(k==Keys.Home?2:1)):group;
                best=k==Keys.Home?starts[targetGroup]:starts[targetGroup+1]-1;
            }else if(k==Keys.Left||k==Keys.Right||k==Keys.Up||k==Keys.Down||k==Keys.PageUp||k==Keys.PageDown){
                bool horizontal=k==Keys.Left||k==Keys.Right;
                int sign=(k==Keys.Left||k==Keys.Up||k==Keys.PageUp)?-1:1;
                int target=s.Y+(horizontal?0:sign*(k==Keys.PageUp||k==Keys.PageDown?Math.Max(1,(Height-48)/Pitch):1));
                long score=long.MaxValue;
                int next=group+sign;
                if(Plan.Paths>0 && groups>1){
                    int slot=ColumnOrder.Slot(group)+sign;
                    next=slot<0||slot>=groups?-1:ColumnOrder.Multi[slot];
                }
                for(int h=0;h<groups;h++){
                    if(h!=group && !(horizontal && h==next) &&
                       !(Plan.Paths==0 && ((group==0 && h==1 && sign>0)||(group!=0 && h==0 && sign<0))))continue;
                    int row=Math.Max(Graph[starts[h]].Y,Math.Min(Graph[starts[h+1]-1].Y,target));
                    int reach=horizontal?2:0;
                    for(int i=FirstInRow(h,row-reach);i<starts[h+1]&&Graph[i].Y<=row+reach;i++){
                        var d=Graph[i];long dx=CenterX(d)-CenterX(s);
                        if(horizontal?sign*dx<=0:sign*(d.Y-s.Y)<=0)continue;
                        long cost=Math.Abs(dx)+Math.Abs(d.Y-target)*6L*cell;
                        if(!horizontal && (d.All.Contains(Selected)||d.Any.Contains(Selected)||s.All.Contains(i)||s.Any.Contains(i)))cost-=4L*cell;
                        if(cost<score){score=cost;best=i;}
                    }
                }
            }else return;
            e.Handled=true;
            if(best!=Selected)Pick(best);
            long x=ScrollX,y=ScrollY,cx=CenterX(Graph[best]),cy=49L+Graph[best].Y*(long)Pitch;
            if(cx-cell-18<x||cx+cell+18>x+Width)x=cx-Width/2;
            if(cy<y+45)y=cy-49;
            else if(cy+88>y+Height)y=cy+88-Height;
            Jump((Panel)Parent,x,y);
        }
        void BranchSize(Panel host){
            if(virtualTree){VirtualSize(host);return;}
            cell=Math.Max(65,Math.Min(88,(host.Width-18)/14));
            int height=(Graph.Max(a=>a.Y)+1)*Pitch+48;
            Size=new Size(42*cell,Math.Max(height,host.Height-SystemInformation.HorizontalScrollBarHeight));
            Invalidate();
        }
        public void MoveToGroup(int group){
            if(Graph==null)return;
            if(virtualTree){
                if(group<0||group>=groups)return;
                int first=starts[group];
                if(Pick!=null)Pick(first);
                Jump((Panel)Parent,GroupWidth(group)>Width && !(Organic && group==2)?CenterX(Graph[first])-Width/2:GroupStart(group),
                    Graph[first].Y*(long)Pitch);
                return;
            }
            int idx=Graph.FindIndex(a=>a.Group==group);
            if(idx<0)return;
            if(Pick!=null)Pick(idx);
            var view=(Panel)Parent;
            view.AutoScrollPosition=new Point(Math.Max(0,7*ColumnOrder.Slot(group)*cell),0);
            Invalidate();
        }
        void Navigate(Keys key){
            var pt=Graph[Selected];
            int best=Selected,score=int.MaxValue;
            for(int t=0;t<Graph.Count;t++){
                var d=Graph[t];int x=d.X-pt.X,y=d.Y-pt.Y;
                bool horizontal=key==Keys.Right||key==Keys.Left;
                if((key==Keys.Right&&x<=0)||(key==Keys.Left&&x>=0)||(key==Keys.Up&&y>=0)||(key==Keys.Down&&y<=0))continue;
                if(!horizontal&&d.Group!=pt.Group)continue;
                int cost=horizontal?Math.Abs(x)+Math.Abs(y)*6:Math.Abs(y)*6+Math.Abs(x);
                if(!horizontal&&(d.All.Contains(Selected)||d.Any.Contains(Selected)||pt.All.Contains(t)||pt.Any.Contains(t)))cost-=4;
                if(cost<score){score=cost;best=t;}
            }
            if(best==Selected||Pick==null)return;
            Pick(best);
            if(best>=slots.Count)return;
            var rr=slots[best];var host=(Panel)Parent;
            var at=host.AutoScrollPosition;int left=-at.X,top=-at.Y;
            if(rr.Left<left+6)left=rr.X-14;
            else if(rr.Right+6>left+host.ClientSize.Width)left=rr.Right-host.ClientSize.Width+14;
            if(rr.Top<top+6)top=rr.Y-50;
            else if(rr.Bottom+6>top+host.ClientSize.Height)top=rr.Bottom-host.ClientSize.Height+10;
            host.AutoScrollPosition=new Point(Math.Max(0,left),Math.Max(0,top));
        }
        void Link(Graphics g,int start,int end,bool any){
            DrawLink(g,start,end,any,slots[start],slots[end]);
        }
        void DrawLink(Graphics g,int start,int end,bool any,Rectangle up,Rectangle down){
            var a=new Point(up.X+up.Width/2,up.Bottom);
            var b=new Point(down.X+down.Width/2,down.Top);
            int y=(b.Y+a.Y)/2;
            if(Graph[start].Y+1<Graph[end].Y)y=b.Y-12;
            bool marked=Organic && (Selected==start || Selected==end || hover==start || hover==end);
            if(Organic && a.X!=b.X){
                // A fork has one continuous crossbar. Offset adjacent merges so
                // two independent prerequisite sets do not look like a single line.
                bool merge=Graph[end].All.Count+Graph[end].Any.Count>1;
                y+=merge?((end%2==0)?1:5):-3;
            }
            using(var line=new Pen(marked?Theme.Gold:any?Theme.C(0xe7bd70):Theme.C(0xbab5a4),marked?2.3f:1.6f)){
                if(any)line.DashPattern=new float[]{4,2};
                g.DrawLines(line,new[]{a,new Point(a.X,y),new Point(b.X,y),b});
                Junction(g,b.X,b.Y-2,line.Color,3);
            }
        }
        void PaintBranches(Graphics g){
            int span=cell*7;
            for(int i=0;i<6;i++){
                var r=new Rectangle(ColumnOrder.Slot(i)*span+3,4,span-6,Height-9);
                if(!g.IsVisible(r))continue;
                using(var brush=new SolidBrush(Theme.C(0x28251f)))g.FillRectangle(brush,r);
                Skin.Row(g,r);
                var hdr=new Rectangle(r.X+4,9,r.Width-8,32);
                Skin.Header(g,hdr);
                var h=ColumnOrder.Names[i]+"  ("+Graph.Count(a=>a.Group==i)+")";
                if(!Skin.Caption(g,h,hdr,18,true))Theme.Text(g,h,hdr,Font,Theme.Ink,true);
            }
            for(int t=0;t<Graph.Count;t++){
                var s=Graph[t];int x=(int)((s.X+1.5)*cell);
                slots.Add(new Rectangle(x-cell+8,49+s.Y*Pitch,cell*2-16,81));
            }
            for(int t=0;t<Graph.Count;t++){
                var s=Graph[t];var box=slots[t];
                foreach(int i in s.All)Link(g,i,t,false);
                foreach(int i in s.Any)Link(g,i,t,true);
                foreach(int i in s.Excludes){
                    var next=slots[i];
                    if(next.X<=box.X||next.Y!=box.Y||next.Left-box.Right>2*cell)continue;
                    int mid=box.Y+box.Height/2;int c=(box.Right+next.Left)/2;
                    using(var pen=new Pen(Theme.C(0xe56e59),2)){
                        g.DrawLine(pen,box.Right,mid,next.Left,mid);g.DrawLine(pen,c-4,mid-6,c+4,mid+6);g.DrawLine(pen,c+4,mid-6,c-4,mid+6);
                    }
                }
            }
            using(var f=Theme.F(12,true))using(var small=Theme.F(12,true)){
                for(int t=0;t<slots.Count;t++){
                    var box=slots[t];if(!g.IsVisible(box))continue;
                    Card(g,t,box,f,small);
                }
            }
        }
        void Card(Graphics g,int t,Rectangle box,Font f,Font small){
            var node=Plan.Nodes[t];bool selected=Selected==t;
            using(var bg=new SolidBrush(Theme.C(0x282623)))g.FillRectangle(bg,box);
            Skin.Row(g,box);
            if(Organic){
                var line=selected?Theme.Gold:hover==t?Theme.Soft:Theme.C(0x5b5649);
                if(selected||hover==t)
                    using(var tint=new SolidBrush(Color.FromArgb(selected?66:34,195,150,56)))g.FillRectangle(tint,box);
                using(var border=new Pen(line,selected?2:1))g.DrawRectangle(border,Rectangle.Inflate(box,-1,-1));
                int cx=box.X+box.Width/2;
                var icon=new Rectangle(cx-48,box.Y+1,45,40);
                if(!Skin.Sprite(g,ModWriter.PreviewIcon(node),icon))Theme.Text(g,(t+1).ToString("00"),icon,f,Theme.Gold,true);
                Theme.Text(g,node.Days+Lang.T(" дн."," d."),new Rectangle(cx,box.Y+5,49,32),small,Theme.Gold,true);
                var caption=new Rectangle(box.Left+4,box.Top+39,box.Width-8,34);
                var measured=TextRenderer.MeasureText(g,node.Name,f,new Size(caption.Width,1000),TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak);
                Fit(g,node.Name,caption,measured.Width>caption.Width||measured.Height>caption.Height?small:f,selected?Theme.Gold:Theme.Ink);
                return;
            }
            if(selected||hover==t){
                using(var tint=new SolidBrush(Color.FromArgb(selected?64:32,192,145,55)))g.FillRectangle(tint,box);
                using(var border=new Pen(selected?Theme.Gold:Theme.Soft,selected?2:1))g.DrawRectangle(border,Rectangle.Inflate(box,-1,-1));
            }
            var ico=new Rectangle(box.X+box.Width/2-47,box.Y+2,37,33);
            if(!Skin.Sprite(g,ModWriter.PreviewIcon(node),ico))Theme.Text(g,(t+1).ToString("00"),ico,f,Theme.Gold,true);
            Theme.Text(g,node.Days+Lang.T(" дн."," d."),new Rectangle(ico.Right+3,box.Y+5,58,31),small,Theme.Gold,true);
            var name=new Rectangle(box.Left+4,box.Top+32,box.Width-8,47);
            Fit(g,node.Name,name,f,selected?Theme.Gold:Theme.Ink);
        }
        readonly List<int> visibleCards=new List<int>();
        void PaintVirtual(Graphics g){
            long left=ScrollX,top=ScrollY;
            int low=(int)Math.Max(0,top/Pitch-1),high=(int)((top+Height)/Pitch+2);
            visibleCards.Clear();
            for(int j=0;j<groups;j++){
                long x=GroupStart(j)-left;
                int a=(int)Math.Max(0,x+3),b=(int)Math.Min(Width,x+GroupWidth(j)-3);
                if(b-a<2)continue;
                var area=new Rectangle(a,4,b-a,Math.Max(1,Height-9));
                using(var brush=new SolidBrush(Theme.C(0x28251f)))g.FillRectangle(brush,area);
                Skin.Row(g,area);
                if(b-a<64)continue;
                var header=new Rectangle(a+4,9,b-a-8,32);
                Skin.Header(g,header);
                string text=(Plan.Paths==0?ClassicNames:ColumnOrder.Names)[j];
                int count=starts[j+1]-starts[j];
                if(Organic){
                    bool current=Selected>=starts[j]&&Selected<starts[j+1];
                    if(current)using(var pen=new Pen(Theme.Gold,2))g.DrawLine(pen,header.X+4,header.Bottom-1,header.Right-4,header.Bottom-1);
                    var label=new Rectangle(header.X+8,header.Y,Math.Max(1,header.Width-51),header.Height);
                    using(var nameFont=Theme.F(14,true))
                    using(var countFont=Theme.F(12,true)){
                        if(label.Width>55)Theme.Text(g,text,label,nameFont,current?Theme.Gold:Theme.Ink,true);
                        var counter=label.Width>55?new Rectangle(header.Right-41,header.Y,37,header.Height):header;
                        Theme.Text(g,count.ToString(),counter,countFont,Theme.Gold,true);
                    }
                }else{
                    text+="  ("+count+")";
                    if(!Skin.Caption(g,text,header,18,true))Theme.Text(g,text,header,Font,Theme.Ink,true);
                }
                if(Plan.Paths==0 && j>0 && b-a>138 && (long)Graph[starts[j]].Y*Pitch-top>=Height){
                    var target=new Rectangle(a+9,48,b-a-18,36);
                    Skin.Field(g,target);
                    Theme.Text(g,Lang.T("↓  Перейти к ветке","↓  Go to branch"),target,Font,Theme.Gold,true);
                }
            }
            if(Height<=44)return;
            var state=g.Save();
            try{
                g.SetClip(new Rectangle(0,43,Width,Height-43),CombineMode.Intersect);
                for(int j=0;j<groups;j++){
                    long x=GroupStart(j)-left;
                    if(Plan.Paths!=0 && (x>Width||x+GroupWidth(j)<0))continue;
                    for(int t=FirstInRow(j,low);t<starts[j+1] && Graph[t].Y<=high;t++){
                        var box=VirtualBox(t,left,top);var s=Graph[t];
                        if(g.IsVisible(box))visibleCards.Add(t);
                        foreach(int i in s.All)VisibleLink(g,i,t,left,top,box,false);
                        foreach(int i in s.Any)VisibleLink(g,i,t,left,top,box,true);
                        if(box.Right< -2*cell||box.Left>Width)continue;
                        foreach(int i in s.Excludes){
                            var next=VirtualBox(i,left,top);
                            if(next.X<=box.X||next.Y!=box.Y||(!Organic && next.Left-box.Right>2*cell))continue;
                            int mid=box.Y+box.Height/2;int c=(box.Right+next.Left)/2;
                            using(var pen=new Pen(Theme.C(0xe56e59),2)){
                                g.DrawLine(pen,box.Right,mid,next.Left,mid);g.DrawLine(pen,c-4,mid-6,c+4,mid+6);g.DrawLine(pen,c+4,mid-6,c-4,mid+6);
                            }
                            break;
                        }
                    }
                }
                using(var f=Theme.F(12,true))
                using(var small=Theme.F(11,true)){
                    foreach(int t in visibleCards)Card(g,t,VirtualBox(t,left,top),f,Organic?small:f);
                }
            }finally{g.Restore(state);}
        }
        void VisibleLink(Graphics g,int start,int end,long left,long top,Rectangle down,bool any){
            if(down.Top<39)return;
            var up=VirtualBox(start,left,top);
            if(up.Bottom>Height || (up.Right<0&&down.Right<0)||(up.Left>Width&&down.Left>Width))return;
            DrawLink(g,start,end,any,up,down);
        }
        static void Fit(Graphics g,string text,Rectangle box,Font f,Color color){
            TextFormatFlags flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak;
            var copy=Lang.Clean(text);
            while(copy.Length>2&&TextRenderer.MeasureText(g,copy,f,new Size(box.Width,1000),flags).Height>box.Height)
                copy=copy.Substring(0,copy.Length-2).TrimEnd()+"…";
            Theme.Text(g,copy,box,f,color,true,true);
        }
    }
}
