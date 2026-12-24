using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Linq;
using System.Collections.Generic;
namespace Forge {
    static class Theme {
        public static Color Bg=C(0x171613),Panel=C(0x242320),Block=C(0x141412),Ink=C(0xf0f0ee),Soft=C(0xd3cfc6),Sub=C(0xaaa79c),Edge=C(0x514d43),Gold=C(0xf5c679),Mint=C(0xadd398),Dark=C(0x10100f);
        public static Color C(int rgb){return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);}
        public static Font F(float px,bool bold=false){return new Font(bold?"Segoe UI Semibold":"Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel);}
        public static void Text(Graphics g,string text,Rectangle rect,Font f,Color c,bool center=false,bool wrap=false){
            TextRenderer.DrawText(g,text,f,rect,c,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping|
                (center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left)|(wrap?TextFormatFlags.WordBreak:TextFormatFlags.SingleLine));
        }
        public static void Logo(Graphics g,float x,float y,float s){
            var save=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(s/40,s/40);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var b=new SolidBrush(Gold))
            using(var p=new Pen(Gold,2.5f)){
                g.DrawPolygon(p,new[]{new Point(20,2),new Point(37,12),new Point(37,29),new Point(20,38),new Point(3,29),new Point(3,12)});
                g.DrawLine(p,20,12,20,34);g.DrawLines(p,new[]{new Point(11,18),new Point(20,24),new Point(29,18)});
                foreach(var t in new[]{new Point(11,17),new Point(20,11),new Point(29,17)})g.FillRectangle(b,t.X-2.5f,t.Y-2.5f,5,5);
            }g.Restore(save);
        }
        public static Label Label(Control p,string t,int x,int y,int w,int h,int size,bool bold=false,Color? c=null){
            var l=new GameLabel{NativeSize=bold && (c==null||c==Ink)?(size>=20?26:size>=17?20:size>=15?18:16):0,Text=t,Font=F(size,bold),AutoSize=false,UseMnemonic=false,ForeColor=c??Ink,TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent};
            l.SetBounds(x,y,w,h);p.Controls.Add(l); return l;
        }
        public static Button Button(Control p,string t,int x,int y,int w,int h,bool main=false){
            var b=new GameButton{Text=t,Primary=main,ForeColor=Ink,Font=F(h>=34?14:13,true)};
            b.SetBounds(x,y,w,h);p.Controls.Add(b);return b;
        }
        public static TextBox Input(Control p,string t,int x,int y,int w,int h,bool multi=false){
            var wrap=new MetalPanel("field");wrap.SetBounds(x,y,w,h);p.Controls.Add(wrap);
            var edit=new TextBox{Text=t,BackColor=Block,ForeColor=Ink,Font=F(15),BorderStyle=BorderStyle.None,Multiline=multi,ScrollBars=ScrollBars.None};
            edit.SetBounds(10,multi?8:(h-20)/2,w-20,h-14);wrap.Controls.Add(edit);
            edit.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|(multi?AnchorStyles.Bottom:0);
            wrap.Click+=delegate{edit.Focus();};return edit;
        }
        public static ComboBox List(Control p, string[] items,int x,int y,int w,int index=0){
            var b=new GameList();b.Items.AddRange(items);b.SelectedIndex=index;b.SetBounds(x,y,w,35);p.Controls.Add(b);return b;
        }
        public static void Line(Control p,int x,int y,int w){var line=new Panel{BackColor=Edge};line.SetBounds(x,y,w,1);p.Controls.Add(line);}
    }
    internal partial class Board:Control{
        public Plan Plan;
        public int Selected;
        public Action<int> Pick;
        public Action Edit;
        List<Rectangle> slots=new List<Rectangle>();
        int hover=-1;
        static readonly string[] oldEnglish={"Politics","Government","Army","Industry","Air force","Navy"};
        static string[] ClassicNames{get{return Lang.En?oldEnglish:Forge.Plan.Names;}}
        static Color[] palette={Theme.Gold,Theme.C(0xe4c89e),Theme.C(0xe4c89e),Theme.C(0xe4c89e),Theme.C(0xe4c89e),Theme.C(0xe4c89e)};
        public Board(){
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.Selectable|ControlStyles.StandardDoubleClick,true);
            BackColor=Theme.Bg;TabStop=true;
        }
        public void SizeTo(Panel host){
            PrepareGraph(host);
            if(Graph!=null){BranchSize(host);return;}
            int h=Plan==null?0:Plan.N()*122+73;
            Size=new Size(Math.Max(200,host.ClientSize.Width-(h>host.ClientSize.Height&&!host.VerticalScroll.Visible?SystemInformation.VerticalScrollBarWidth:0)),Math.Max(host.ClientSize.Height,h));
            if(Width!=host.ClientSize.Width) Width=host.ClientSize.Width;
            Invalidate();
        }
        int Hit(Point p){return virtualTree?VirtualHit(p):slots.FindIndex(x=>x.Contains(p));}
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);int h=Hit(e.Location);
            if(h!=hover){hover=h;Invalidate();}
            Cursor=h>=0 || (virtualTree && HeaderAt(e.Location)>=0)?Cursors.Hand:Cursors.Default;
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=-1;Cursor=Cursors.Default;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);int i=Hit(e.Location);Focus();
            if(i>=0 && Pick!=null)Pick(i);
            else if(virtualTree && e.Button==MouseButtons.Left)MoveToGroup(HeaderAt(e.Location));
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);if(Hit(e.Location)>=0&&Edit!=null)Edit();}
        protected override bool IsInputKey(Keys keyData){
            var k=keyData&Keys.KeyCode;
            if(virtualTree && (k==Keys.Home||k==Keys.End||k==Keys.PageUp||k==Keys.PageDown))return true;
            return keyData==Keys.Up||keyData==Keys.Down||keyData==Keys.Left||keyData==Keys.Right||base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            base.OnKeyDown(e); if(Plan==null)return;
            int i=Selected,n=Plan.N();
            if(e.KeyCode==Keys.Enter && Edit!=null){Edit();return;}
            if(virtualTree){VirtualNavigate(e);return;}
            if(Graph!=null){
                if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Right||e.KeyCode==Keys.Up||e.KeyCode==Keys.Down)Navigate(e.KeyCode);
                return;
            }
            if(e.KeyCode==Keys.Up && i>0)i=i>=n && i%n==0?n-1:i-1;
            if(e.KeyCode==Keys.Down && (i<n || i%n!=n-1))i=i==n-1?n*3:i+1;
            if(e.KeyCode==Keys.Right&&i>=n&&i<5*n)i+=n;
            if(e.KeyCode==Keys.Left&&i>=2*n)i-=n;
            if(i!=Selected && Pick!=null){Pick(i);var panel=(Panel)Parent;int top=-panel.AutoScrollPosition.Y;if(i<slots.Count){var box=slots[i];if(box.Top<top || box.Bottom>top+panel.ClientSize.Height) panel.AutoScrollPosition=new Point(0,Math.Max(0,box.Y-80));}}
        }
        static void Junction(Graphics g,int x,int y,Color c,int s=4){
            using(var b=new SolidBrush(c))g.FillPolygon(b,new[]{new Point(x-s,y),new Point(x,y-s),new Point(x+s,y),new Point(x,y+s)});
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);var g=e.Graphics; int w=Width,h=Height;slots.Clear();
            if(virtualTree){PaintVirtual(g);return;}
            if(Graph!=null){PaintBranches(g);return;}
            Skin.Row(g,new Rectangle(0,0,w,h));
            if(Plan==null){
                int y=h/2-84;
                using(var pen=new Pen(Theme.C(0x786a50),1.6f)){
                    g.DrawLine(pen,w/2,y+46,w/2,y+68);
                    g.DrawLine(pen,w/2-158,y+68,w/2+158,y+68);
                    for(int k=-2;k<=2;k++){
                        int xx=w/2+79*k;
                        g.DrawLine(pen,xx,y+68,xx,y+86);
                        Junction(g,xx,y+88,palette[k+3],6);
                    }
                }
                if(!Skin.Sprite(g,"interface/goals/goal_generic_political_pressure",new Rectangle(w/2-50,y-35,100,89)))Theme.Logo(g,w/2-24,y-3,48);
                using(var title=Theme.F(22,true))using(var f=Theme.F(15)){
                    Theme.Text(g,Lang.T("С чего начнётся история?","Where will your story begin?"),new Rectangle(12,y+111,w-24,34),title,Theme.Ink,true);
                    Theme.Text(g,Lang.T("Выберите страну и опишите сценарий или откройте сохранённый проект.","Choose a country and describe your scenario, or open a saved project."),new Rectangle(12,y+147,w-24,42),f,Theme.Soft,true,true);
                }
                return;
            }
            int n=Plan.N(),cx=w/2,first=19,split=first+n*46+4;
            int step=(w-24)/5, margin=(w-5*step)/2;
            for(int i=0;i<n;i++)slots.Add(new Rectangle(cx-199,first+i*46,398,36));
            for(int group=0;group<5;group++)
                for(int row=0;row<n;row++)slots.Add(new Rectangle(margin+5+group*step,split+41+row*76,step-10,62));
            using(var pen=new Pen(Theme.C(0x928770),1.4f))
            using(var f=Theme.F(12,true)){
                g.DrawLine(pen,cx,first+10,cx,split);
                g.DrawLine(pen,slots[n].X+slots[n].Width/2,split,slots[5*n].X+slots[n].Width/2,split);
                Junction(g,cx,split,Theme.Gold,5);
                for(int b=1;b<=5;b++){
                    int xx=slots[b*n].X+slots[b*n].Width/2;
                    g.DrawLine(pen,xx,split,xx,split+9);
                    g.DrawLine(pen,xx,split+33,xx,slots[b*n+n-1].Y+5);
                    var caption=new Rectangle(xx-step/2+4,split+6,step-8,30);
                    Skin.Header(g,caption);
                    if(!Skin.Caption(g,ClassicNames[b],caption,16,true))Theme.Text(g,ClassicNames[b],caption,f,Theme.Ink,true);
                }
            }
            using(var f=Theme.F(14,true))using(var small=Theme.F(12))using(var num=Theme.F(12,true)){
                for(int i=0;i<slots.Count;i++){
                    var box=slots[i];var node=Plan.Nodes[i];bool sel=i==Selected;
                    var tint=palette[i/n];var edge=sel?Theme.Gold:i==hover?tint:Theme.Edge;
                    using(var baseFill=new SolidBrush(Theme.C(0x282623)))g.FillRectangle(baseFill,box);
                    Skin.Row(g,box);
                    if(sel||i==hover){
                        using(var fill=new SolidBrush(Color.FromArgb(sel?60:32,193,153,76)))g.FillRectangle(fill,box);
                        using(var pen=new Pen(edge,sel?2:1))g.DrawRectangle(pen,Rectangle.Inflate(box,-1,-1));
                    }
                    string icon=ModWriter.PreviewIcon(node);
                    string days=node.Days+Lang.T(" дн."," d.");
                    if(i<n){
                        Skin.Sprite(g,icon,new Rectangle(box.X+7,box.Y+1,38,34));
                        Theme.Text(g,Lang.Clean(node.Name),new Rectangle(box.X+53,box.Y,286,box.Height),f,sel?Theme.Gold:Theme.Ink);
                        Theme.Text(g,days,new Rectangle(box.Right-51,box.Y,48,box.Height),small,Theme.Soft);
                    }else{
                        int iconSize=box.Width>=175?48:box.Width>=144?36:0;
                        Skin.Sprite(g,icon,new Rectangle(box.X+4,box.Y+(box.Height-(iconSize*8/9))/2,iconSize,iconSize*8/9));
                        var textRect=new Rectangle(box.X+iconSize+9,box.Y+19,box.Width-iconSize-16,40);
                        Theme.Text(g,days,new Rectangle(textRect.X,box.Y+2,textRect.Width,19),small,tint);
                        Fit(g,node.Name,textRect,small,sel?Theme.Gold:Theme.Ink);
                    }
                }
            }
        }
    }
}
