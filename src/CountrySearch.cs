using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Forge {
    internal sealed class CountrySearch:MetalPanel,IMessageFilter {
        static readonly Dictionary<string,string[]> names=CollectNames();
        static Dictionary<string,string[]> CollectNames(){
            var extra=new Dictionary<string,string[]>{
                {"DDR",new[]{"ГДР","Германская Демократическая Республика","Восточная Германия","GDR","East Germany"}},
                {"WGR",new[]{"ФРГ","Федеративная Республика Германия","Западная Германия","FRG","West Germany"}},
                {"GER",new[]{"Третий рейх","Рейх","Германский рейх","Germany","Deutschland","German Reich","Third Reich"}},
                {"SOV",new[]{"Советский Союз","Союз Советских Социалистических Республик","Россия","РСФСР","USSR","Soviet Union"}},
                {"ENG",new[]{"Англия","Британия","Соединённое Королевство","United Kingdom","Britain","UK"}},
                {"USA",new[]{"Соединённые Штаты Америки","Америка","Североамериканские Соединённые Штаты","United States","America"}},
                {"FRA",new[]{"Французская Республика","France"}},{"HOL",new[]{"Голландия","Holland"}},
                {"RAJ",new[]{"Индия","India"}},{"JAP",new[]{"Японская империя","Japan"}},
                {"PRC",new[]{"КНР","Китайская Народная Республика"}},{"CHI",new[]{"Китайская Республика","China"}}
            };
            var raw=Countries.All.ToDictionary(x=>x.Key,x=>new List<string>{x.Value});
            foreach(var pair in extra)if(raw.ContainsKey(pair.Key))raw[pair.Key].AddRange(pair.Value);
            foreach(var pair in raw){string english=Lang.Country(pair.Key,true);if(english!=pair.Key)pair.Value.Add(english);}
            return raw.ToDictionary(x=>x.Key,x=>x.Value.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        }
        public static IEnumerable<string> Aliases(string tag){
            string[] set;
            return tag!=null&&names.TryGetValue(tag,out set)?set:new string[0];
        }
        public static string LabelFor(string tag){
            string name=tag=="GER"?Lang.T("Третий рейх","German Reich"):tag=="DDR"?Lang.T("ГДР","East Germany"):tag=="WGR"?Lang.T("ФРГ","West Germany"):Lang.Country(tag);
            return name+"  ·  "+tag;
        }
        static string Normal(string text){return (text??"").Trim().ToUpperInvariant().Replace('Ё','Е');}
        static int MatchRank(string tag,string q){
            if(q=="")return 5;
            if(tag==q)return 0;
            int rank=tag.StartsWith(q,StringComparison.Ordinal)?2:9;
            foreach(string alias in Aliases(tag)){
                string a=Normal(alias);
                if(a==q)return 1;
                if(a.StartsWith(q,StringComparison.Ordinal))rank=Math.Min(rank,3);
                else if(a.Contains(" "+q))rank=Math.Min(rank,4);
            }
            return rank;
        }
        static string[] Filter(IEnumerable<string> available,string query){
            string q=Normal(query);
            return available.Select(tag=>new{tag,rank=MatchRank(tag,q)}).Where(x=>x.rank<9).OrderBy(x=>x.rank).ThenBy(x=>q.Length==0?0:x.tag=="GER"?-1:Countries.All[x.tag].Length).Select(x=>x.tag).ToArray();
        }
        public static string[] Matches(string query){return Filter(Countries.All.Keys,query);}

        readonly string[] tags;
        readonly TextBox edit;
        readonly ListBox menu;
        string[] results=new string[0];
        bool writing;
        int selected=-1,previous;
        Form owner;
        public event EventHandler SelectedIndexChanged;
        internal string Query{get{return edit.Text;}set{edit.Text=value;}}
        public string SelectedTag{get{return selected<0?null:tags[selected];}}
        public int SelectedIndex{
            get{return selected;}
            set{
                if(value< -1||value>=tags.Length)throw new ArgumentOutOfRangeException("value");
                CloseMenu();
                writing=true;
                edit.Text=value<0?"":LabelFor(tags[value]);
                edit.Select(0,0);
                if(value>=0)previous=value;
                writing=false;
                SelectValue(value);
            }
        }
        void SelectValue(int index){
            edit.ForeColor=index<0?Theme.Gold:Theme.Ink;
            if(selected==index)return;
            selected=index;
            if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
        }
        public CountrySearch(Control parent,string[] available,int x,int y,int width):base("field"){
            tags=available;
            SetBounds(x,y,width,32);TabStop=false;parent.Controls.Add(this);
            edit=new TextBox{AccessibleName=Lang.T("Поиск по названию страны или тегу","Search by country name or tag"),MaxLength=100,BackColor=Theme.Block,BorderStyle=BorderStyle.None,Font=Theme.F(14,true)};
            edit.SetBounds(10,6,width-43,21);edit.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;Controls.Add(edit);
            menu=new ListBox{IntegralHeight=false,TabStop=false,BorderStyle=BorderStyle.FixedSingle,BackColor=Theme.Block,ForeColor=Theme.Ink,Font=Theme.F(14,true),DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=26};
            menu.DrawItem+=delegate(object o,DrawItemEventArgs e){
                if(e.Index<0||e.Index>=menu.Items.Count)return;
                using(var brush=new SolidBrush((e.State&DrawItemState.Selected)!=0?Theme.C(0x584d37):Theme.Block))e.Graphics.FillRectangle(brush,e.Bounds);
                Theme.Text(e.Graphics,menu.Items[e.Index].ToString(),Rectangle.Inflate(e.Bounds,-8,0),menu.Font,results.Length==0?Theme.Sub:Theme.Ink);
            };
            menu.MouseDown+=delegate(object o,MouseEventArgs e){
                if(e.Button!=MouseButtons.Left)return;
                int row=menu.IndexFromPoint(e.Location);
                if(row>=0&&row<results.Length)Accept(row);
            };
            bool first=false;
            edit.Enter+=delegate{edit.SelectAll();first=Control.MouseButtons==MouseButtons.Left;};
            edit.MouseUp+=delegate{if(first&&!IsOpen)edit.SelectAll();first=false;};
            edit.TextChanged+=delegate{
                if(writing)return;
                results=Filter(tags,edit.Text);
                bool resolved=Normal(edit.Text)!=""&&(results.Length==1||(results.Length>0&&MatchRank(results[0],Normal(edit.Text))<=1));
                SelectValue(resolved?Array.IndexOf(tags,results[0]):-1);
                if(edit.Focused)OpenMenu(0);
            };
            edit.KeyDown+=KeysInSearch;menu.KeyDown+=KeysInSearch;
            edit.LostFocus+=Lost;menu.LostFocus+=Lost;
            Paint+=delegate(object o,PaintEventArgs e){
                if(!Skin.Sprite(e.Graphics,"interface/expand_button",new Rectangle(Width-26,6,19,19)))Theme.Text(e.Graphics,"▼",new Rectangle(Width-25,0,22,Height),Font,Theme.Gold);
            };
            MouseDown+=delegate(object o,MouseEventArgs e){
                if(e.Button!=MouseButtons.Left)return;
                edit.Focus();edit.SelectAll();
                if(IsOpen)Finish();else{results=tags;OpenMenu(Math.Max(0,selected));}
            };
            VisibleChanged+=delegate{if(!Visible)CloseMenu();};
            SelectedIndex=tags.Length==0?-1:0;
        }
        bool IsOpen{get{return owner!=null;}}
        void Lost(object sender,EventArgs e){
            if(IsHandleCreated&&!IsDisposed)BeginInvoke((Action)delegate{if(!IsDisposed&&!edit.Focused&&!menu.Focused)Finish();});
        }
        void Finish(){
            if(!IsOpen)return;
            if(selected>=0)SelectedIndex=selected;
            else CloseMenu();
        }
        void Accept(int row){
            if(row<0||row>=results.Length)return;
            SelectedIndex=Array.IndexOf(tags,results[row]);
            edit.Focus();edit.SelectAll();
        }
        void KeysInSearch(object sender,KeyEventArgs e){
            if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up||e.KeyCode==Keys.F4){
                if(!IsOpen){results=tags;OpenMenu(Math.Max(0,selected));}
                else if(e.KeyCode==Keys.F4)Finish();
                else if(results.Length>0)menu.SelectedIndex=Math.Max(0,Math.Min(results.Length-1,menu.SelectedIndex+(e.KeyCode==Keys.Up?-1:1)));
            }else if(e.KeyCode==Keys.Enter&&IsOpen)Accept(menu.SelectedIndex);
            else if(e.KeyCode==Keys.Escape&&IsOpen){SelectedIndex=tags.Length==0?-1:previous;edit.SelectAll();}
            else return;
            e.SuppressKeyPress=true;
        }
        void OpenMenu(int row){
            if(!IsOpen){
                owner=FindForm();
                if(owner==null)return;
                owner.Deactivate+=HideMenu;owner.Resize+=HideMenu;
                owner.Controls.Add(menu);
                Application.AddMessageFilter(this);
            }
            menu.BeginUpdate();menu.Items.Clear();
            if(results.Length==0)menu.Items.Add(Lang.T("Нет совпадений","No matches"));
            else menu.Items.AddRange(results.Select(LabelFor).ToArray());
            int h=Math.Min(8,menu.Items.Count)*menu.ItemHeight+2;
            Point pos=owner.PointToClient(PointToScreen(Point.Empty));
            int width=Math.Min(owner.ClientSize.Width,Math.Max(Width,344));
            int below=owner.ClientSize.Height-pos.Y-Height;
            bool above=h>below&&pos.Y>below;
            h=Math.Min(h,above?pos.Y:below);
            menu.SetBounds(Math.Max(0,Math.Min(pos.X,owner.ClientSize.Width-width)),above?pos.Y-h:pos.Y+Height,width,Math.Max(28,h));
            if(results.Length>0)menu.SelectedIndex=row;
            menu.EndUpdate();menu.BringToFront();
        }
        void HideMenu(object sender,EventArgs e){CloseMenu();}
        public bool PreFilterMessage(ref Message msg){
            if(msg.Msg==0x100&&(edit.Focused||menu.Focused)){
                Keys key=(Keys)(int)msg.WParam;
                if(key==Keys.Enter||key==Keys.Escape){
                    KeysInSearch(edit,new KeyEventArgs(key));return true;
                }
            }
            if(msg.Msg==0x201||msg.Msg==0x204||msg.Msg==0x20A||msg.Msg==0xA1){
                Control target=Control.FromHandle(msg.HWnd);
                if(target!=menu&&target!=this&&target!=edit)Finish();
            }
            return false;
        }
        void CloseMenu(){
            if(owner==null)return;
            Application.RemoveMessageFilter(this);
            owner.Deactivate-=HideMenu;owner.Resize-=HideMenu;
            owner.Controls.Remove(menu);owner=null;
        }
        protected override void Dispose(bool disposing){
            if(disposing){CloseMenu();if(menu!=null)menu.Dispose();}
            base.Dispose(disposing);
        }
    }
}
