using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Globalization;
using System.Collections.Generic;

namespace Forge {
    internal sealed class ScrollTrim:Control {
        readonly Panel owner;
        readonly bool vertical;
        int delta;
        bool drag;
        int Span{get{return vertical?Height:Width;}}
        int Current{get{return -(vertical?owner.AutoScrollPosition.Y:owner.AutoScrollPosition.X);}}
        int Range{get{return Math.Max(1,vertical?owner.DisplayRectangle.Height-owner.ClientSize.Height:owner.DisplayRectangle.Width-owner.ClientSize.Width);}}
        public ScrollTrim(Panel panel,bool y){
            owner=panel;vertical=y;DoubleBuffered=true;ResizeRedraw=true;TabStop=false;Cursor=Cursors.Hand;BackColor=Theme.Bg;
            owner.Parent.Controls.Add(this);BringToFront();
            owner.Scroll+=delegate{Invalidate();};
            owner.SizeChanged+=delegate{UpdateTrack();};owner.LocationChanged+=delegate{UpdateTrack();};
            owner.Layout+=delegate{UpdateTrack();};
            owner.MouseWheel+=delegate{Invalidate();};
            foreach(Control c in owner.Controls)c.LocationChanged+=delegate{Invalidate();};
            UpdateTrack();
        }
        public void UpdateTrack(){
            if(IsDisposed||owner.IsDisposed)return;
            var r=owner.Bounds;var size=owner.ClientSize;
            bool show=vertical?owner.VerticalScroll.Visible:owner.HorizontalScroll.Visible;
            if(show){
                if(vertical)SetBounds(r.X+size.Width,r.Y,Math.Max(1,r.Width-size.Width),size.Height);
                else SetBounds(r.X,r.Y+size.Height,size.Width,Math.Max(1,r.Height-size.Height));
            }
            Visible=show;Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){Skin.Scroll(e.Graphics,ClientRectangle,vertical,(double)Current/Range);}
        void SetOffset(int v){
            v=Math.Max(0,Math.Min(Range,v));
            var p=owner.AutoScrollPosition;
            owner.AutoScrollPosition=vertical?new Point(-p.X,v):new Point(v,-p.Y);Invalidate();
        }
        int Offset(MouseEventArgs e){return vertical?e.Y:e.X;}
        void MoveDrag(int value){SetOffset((int)Math.Round((double)(value-delta-24)*Range/(double)Math.Max(1,Span-48)));}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
            int v=Offset(e);
            if(v<16||v>=Span-16){SetOffset(Current+(vertical?72:120)*(v<16?-1:1));return;}
            drag=true;Capture=true;delta=v-(24+(int)Math.Round((double)Current*(Span-48)/(double)Range));
            if(Math.Abs(delta)>8){delta=0;MoveDrag(v);}
        }
        protected override void OnMouseMove(MouseEventArgs e){if(drag&&Capture)MoveDrag(Offset(e));base.OnMouseMove(e);}
        protected override void OnMouseUp(MouseEventArgs e){drag=false;Capture=false;base.OnMouseUp(e);}
        protected override void OnMouseWheel(MouseEventArgs e){SetOffset(Current-(e.Delta>0?100:-100));}
    }
    internal class MetalPanel:Panel {
        public string Face;
        public MetalPanel(string name="window"){
            Face=name;DoubleBuffered=true;ResizeRedraw=true;BackColor=Theme.Bg;
        }
        protected override void OnPaintBackground(PaintEventArgs e){
            var g=e.Graphics;var r=ClientRectangle;
            if(Width<3||Height<3)return;
            base.OnPaintBackground(e);
            switch(Face){
                case "field":Skin.Field(g,r);break;
                case "row":Skin.Row(g,r);break;
                case "bar":Skin.Header(g,r);break;
                default:Skin.Window(g,r);break;
            }
        }
    }
    internal class GameLabel:Label{
        public int NativeSize;
        public GameLabel(){DoubleBuffered=true;UseMnemonic=false;AutoEllipsis=true;}
        protected override void OnPaint(PaintEventArgs e){
            if(Text.Length==0)return;
            var r=ClientRectangle;
            bool mid=TextAlign==ContentAlignment.MiddleCenter;
            bool right=TextAlign==ContentAlignment.MiddleRight;
            if(NativeSize>0 && !right && Enabled && Skin.Caption(e.Graphics,Text,r,NativeSize,mid))return;
            if(NativeSize==0&&TextAlign!=ContentAlignment.MiddleRight){base.OnPaint(e);return;}
            var flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
            if(mid)flags|=TextFormatFlags.HorizontalCenter;if(right)flags|=TextFormatFlags.Right;
            r.Offset(1,1);TextRenderer.DrawText(e.Graphics,Text,Font,r,Color.Black,flags);r.Offset(-1,-1);
            TextRenderer.DrawText(e.Graphics,Text,Font,r,ForeColor,flags);
        }
    }
    internal class GameButton:Button{
        public bool Primary;
        bool over,down;
        public GameButton(){DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseMnemonic=false;Cursor=Cursors.Hand;BackColor=Theme.Bg;}
        protected override void OnMouseEnter(EventArgs e){over=true;base.OnMouseEnter(e);Invalidate();}
        protected override void OnMouseLeave(EventArgs e){over=down=false;base.OnMouseLeave(e);Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){down=false;base.OnMouseUp(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var r=ClientRectangle;
            Skin.Button(g,r,over||Primary,down,Enabled);
            if(Primary&&Enabled)using(var pen=new Pen(Color.FromArgb(120,199,179,118)))g.DrawRectangle(pen,4,4,Width-9,Height-9);
            r.Inflate(-7,-1); if(down)r.Offset(1,1);
            if(!Enabled||!Skin.Caption(g,Text,r,Height>=34?18:16,true))
                Theme.Text(g,Text,r,Font,Enabled?Theme.Ink:Theme.Sub,true);
            if(Focused&&ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-6,-5),Theme.Gold,Theme.Bg);
        }
    }
    internal class GameList:ComboBox{
        public GameList(){
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
            DropDownStyle=ComboBoxStyle.DropDownList;DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=26;MaxDropDownItems=13;IntegralHeight=false;
            BackColor=Theme.Block;ForeColor=Theme.Ink;FlatStyle=FlatStyle.Flat;Font=Theme.F(14,true);DropDownHeight=338;Cursor=Cursors.Hand;
        }
        protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
        protected override void OnDropDownClosed(EventArgs e){base.OnDropDownClosed(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;Skin.Field(g,ClientRectangle);
            var r=new Rectangle(11,0,Width-40,Height);
            if(!Skin.Caption(g,Text,r,16,false))Theme.Text(g,Text,r,Font,Theme.Ink);
            if(!Skin.Sprite(g,"interface/expand_button",new Rectangle(Width-26,(Height-19)/2,19,19)))Theme.Text(g,"▼",new Rectangle(Width-25,0,22,Height),Font,Theme.Gold);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,r,Theme.Soft,Theme.Block);
        }
        protected override void OnDrawItem(DrawItemEventArgs e){
            if(e.Index<0||e.Index>=Items.Count)return;
            bool sel=(e.State&DrawItemState.Selected)!=0;
            using(var b=new SolidBrush(sel?Theme.C(0x584d37):Theme.Block))e.Graphics.FillRectangle(b,e.Bounds);
            var r=Rectangle.Inflate(e.Bounds,-8,0);var text=Items[e.Index].ToString();
            if(!Skin.Caption(e.Graphics,text,r,16,false))Theme.Text(e.Graphics,text,r,Font,Theme.Ink);
        }
    }
    internal class RuleSection:Panel{
        public readonly int Full;
        public const int Bar=36;
        public bool Folded;
        readonly string heading;
        public Action Changed;
        public RuleSection(Control parent,string text,int width,int full){
            Full=full;heading=text;Width=width;Height=full;DoubleBuffered=true;ResizeRedraw=true;
            BackColor=Theme.Panel;parent.Controls.Add(this);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;Skin.Header(g,new Rectangle(0,0,Width,Bar));
            var rect=new Rectangle(38,1,Width-50,Bar-2);
            if(!Skin.Caption(g,heading,rect,20,false))Theme.Text(g,heading,rect,Font,Theme.Ink);
            if(!Folded&&Skin.Sprite(g,"interface/expand_button",new Rectangle(10,9,19,19)))return;
            Theme.Text(g,Folded?"▶":"▼",new Rectangle(9,0,20,Bar),Font,Theme.Gold,true);
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);Cursor=e.Y<Bar?Cursors.Hand:Cursors.Default;}
        protected override void OnMouseClick(MouseEventArgs e){
            base.OnMouseClick(e);if(e.Button==MouseButtons.Left&&e.Y<Bar){
                Folded=!Folded;Height=Folded?Bar:Full;if(Changed!=null)Changed();Invalidate();
            }
        }
        public Label Row(int top,string text,string icon="",int height=40){
            var p=new MetalPanel("row");p.SetBounds(1,top,Width-2,height);Controls.Add(p);
            if(icon.Length>0)p.Paint+=delegate(object s,PaintEventArgs e){Skin.Sprite(e.Graphics,"game_rules/"+icon,new Rectangle(8,(height-28)/2,27,28));};
            int x=icon.Length>0?42:16;
            return Theme.Label(p,text,x,0,Width>450?265:113,height,15,true);
        }
    }
    internal static class Money {
        public static string Usd(decimal d){return "$"+d.ToString("0.0000##",CultureInfo.InvariantCulture);}
        public static string Number(decimal d){return d.ToString("0.00#######",CultureInfo.InvariantCulture);}
        public static bool Read(string text,out decimal d){
            return decimal.TryParse(text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out d)&&d>=0&&d<=1000000m;
        }
    }
    internal class PriceDialog:ForgeForm{
        public PriceDialog(Billing bill,int service,string model){
            Text=Lang.T("Тарифы и расходы","Pricing and session costs");ClientSize=new Size(550,469);AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;MinimizeBox=MaximizeBox=false;Font=Theme.F(14);ForeColor=Theme.Ink;BackColor=Theme.Panel;
            var pane=new MetalPanel();pane.Dock=DockStyle.Fill;Controls.Add(pane);
            Theme.Label(pane,Ai.Providers[service]+"   /   "+model,22,9,508,42,18,true).TextAlign=ContentAlignment.MiddleCenter;
            var sec=new RuleSection(pane,Lang.T("Цена за 1 млн токенов, USD","Price per million tokens, USD"),518,156);sec.Location=new Point(16,54);sec.Changed=()=>{sec.Folded=false;sec.Height=sec.Full;};
            var r=bill.Rates(service,model);
            var input=Theme.Input(sec.Row(36,Lang.T("Входные токены","Input tokens")).Parent,r==null?"":Money.Number(r.Input),302,4,204,32);
            var cache=Theme.Input(sec.Row(76,Lang.T("Входные из кеша","Cached input")).Parent,r==null?"":Money.Number(r.Cached),302,4,204,32);
            var output=Theme.Input(sec.Row(116,Lang.T("Выходные токены","Output tokens")).Parent,r==null?"":Money.Number(r.Output),302,4,204,32);
            string hint=bill.IsManual(service,model)?Lang.T("Заданы свои цены до закрытия приложения.","Custom prices apply until you close the editor."):r==null?Lang.T("Для этой модели укажите стоимость всех трёх позиций.","Enter all three prices for this model."):service==2&&model=="google/gemini-3.7-flash"?Lang.T("Тариф Gemini по акции. Сверьте цену с OpenRouter перед запросом. Фактическая сумма от сервиса имеет приоритет.","Promotional Gemini rate. Check the current price on OpenRouter. The cost reported by the provider takes priority."):service==1?Lang.T("Цена по времени UTC без поправки на праздники. Для резерва используется пиковая ставка.","Rates use UTC and do not account for holidays. The reserve uses peak pricing."):Lang.T("Базовые ставки. Если сервис передаёт стоимость, она имеет приоритет.","Default rates. The cost reported by the provider takes priority.");
            Theme.Label(pane,hint,24,214,508,47,14,false,Theme.Soft);
            var u=bill.Last;
            string detail=u==null?Lang.T("Платных запросов пока не было.","No paid requests yet."):u.Uncertain?Lang.T("Расход последнего запроса не подтверждён. Резерв сохранён.","Last request cost unconfirmed. The reserve remains on hold."):Lang.T("Последний запрос   ","Last request   ")+Money.Usd(u.Cost)+"   ·   "+(u.ProviderCost?Lang.T("сумма от API","reported by API"):Lang.T("расчёт по токенам","token estimate"))+Lang.T("\nВход ","\nInput ")+u.Input+Lang.T("   /   из кеша ","   /   cached ")+u.Cached+Lang.T("   /   выход ","   /   output ")+u.Output;
            var stat=new MetalPanel("row");stat.SetBounds(17,267,516,134);pane.Controls.Add(stat);
            Theme.Label(stat,detail,12,6,490,48,14,false,Theme.Gold);
            Theme.Label(stat,Lang.T("За сеанс     ","Session     ")+Money.Usd(bill.Spent)+Lang.T("     ·     Резерв     ","     ·     Reserved     ")+Money.Usd(bill.Reserved)+Lang.T("\nВход ","\nInput ")+bill.Input+Lang.T("   /   из кеша ","   /   cached ")+bill.Cached+Lang.T("   /   выход ","   /   output ")+bill.Output+Lang.T("\nДоступно по лимиту     ","\nRemaining     ")+Money.Usd(bill.Remaining),12,54,490,72,14);
            var reset=Theme.Button(pane,Lang.T("Вернуть тариф","Reset rates"),18,414,163,38);var cancel=Theme.Button(pane,Lang.T("Отмена","Cancel"),258,414,120,38);var ok=Theme.Button(pane,Lang.T("Применить","Apply"),387,414,144,38,true);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            reset.Click+=delegate{bill.ResetRates(service,model);DialogResult=DialogResult.OK;};
            ok.Click+=delegate{
                decimal a,b,c;
                if(!Money.Read(input.Text,out a)||!Money.Read(cache.Text,out b)||!Money.Read(output.Text,out c)||a==0||c==0){MessageBox.Show(this,Lang.T("Проверьте цены в долларах за миллион токенов. Ноль допустим только для кеша.","Check USD prices per million tokens. Only cached input may cost zero."));return;}
                if(r==null||a!=r.Input||b!=r.Cached||c!=r.Output)bill.SetRates(service,model,a,b,c);
                DialogResult=DialogResult.OK;
            };
        }
    }
}
