using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Linq;
using System.Collections.Generic;
namespace Forge {
    internal class RouteDialog:PaintedDialog{
        public RouteDialog(Plan p):this(p,null){}
        public RouteDialog(Plan p,List<Spot> preview){
            Text=Lang.T("Политические пути   /   ","Political paths   /   ")+Lang.Country(p.Tag);
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;MaximizeBox=MinimizeBox=false;
            int rows=Math.Min(p.Paths,3),start=0,rail=p.Paths>rows?25:0;
            AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(742,239+114*rows);BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            Theme.Label(this,Lang.T("Название дерева","Tree title"),20,12,460,24,15,true);
            var title=Theme.Input(this,p.Title,21,40,699,35);title.MaxLength=85;
            var choices=Forge.Layout.Choices(preview??p.LayoutInfo());var options=Plan.Regimes.Keys.ToList();
            var regime=new ComboBox[rows];var states=new TextBox[rows];var parties=new TextBox[rows];
            var labels=new Label[rows];
            var initial=new Outcome{Regime=p.Regime,NewName=p.NewName,Party=p.Party};
            var drafts=new Dictionary<int,Outcome>();
            Func<int,Outcome> read=index=>{
                Outcome edited;
                if(drafts.TryGetValue(index,out edited))return edited;
                return index==0?initial:p.Alternatives[index-1];
            };
            for(int i=0;i<rows;i++){
                int y=87+114*i;
                var header=new MetalPanel("bar");header.SetBounds(18,y,705-rail,32);Controls.Add(header);
                labels[i]=Theme.Label(header,"",16,0,670-rail,32,15,true);
                Theme.Label(this,Lang.T("Власть","Government"),22,y+35,180,22,14,true);
                Theme.Label(this,Lang.T("Страна","Country"),210,y+35,238,22,14,true);
                Theme.Label(this,Lang.T("Партия","Party"),470,y+35,248,22,14,true);
                regime[i]=Theme.List(this,options.Select(k=>Plan.Regimes[k]).ToArray(),22,y+60,177);
                states[i]=Theme.Input(this,"",209,y+60,250,33);states[i].MaxLength=80;
                parties[i]=Theme.Input(this,"",469,y+60,251-rail,33);parties[i].MaxLength=75;
            }
            Action remember=delegate{
                for(int i=0;i<rows;i++){
                    var old=read(start+i);string key=options[regime[i].SelectedIndex];
                    if(old.Regime!=key||states[i].Text!=old.NewName||parties[i].Text!=old.Party)
                        drafts[start+i]=new Outcome{Regime=key,NewName=states[i].Text,Party=parties[i].Text};
                }
            };
            Action show=delegate{
                for(int i=0;i<rows;i++){
                    int index=start+i;var o=read(index);
                    labels[i].Text=Lang.T("Путь ","Path ")+(index+1)+(rail==0?"":Lang.T(" из "," of ")+p.Paths)+"    /    "+p.Nodes[choices[index]].Name;
                    regime[i].SelectedIndex=options.IndexOf(o.Regime);
                    states[i].Text=o.NewName;parties[i].Text=o.Party;
                }
            };
            show();
            if(rail>0){
                var bar=new VScrollBar{Minimum=0,Maximum=p.Paths-1,LargeChange=rows,SmallChange=1};
                bar.SetBounds(704,87,18,114*rows-16);Controls.Add(bar);
                bar.ValueChanged+=delegate{remember();start=bar.Value;show();};
                MouseWheel+=delegate(object sender,MouseEventArgs e){
                    bar.Value=Math.Max(0,Math.Min(p.Paths-rows,start-Math.Sign(e.Delta)));
                };
                KeyPreview=true;
                KeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.KeyCode!=Keys.PageUp&&e.KeyCode!=Keys.PageDown)return;
                    bar.Value=Math.Max(0,Math.Min(p.Paths-rows,start+(e.KeyCode==Keys.PageUp?-rows:rows)));
                    e.SuppressKeyPress=true;
                };
            }
            int next=87+114*rows;
            Theme.Label(this,p.Shape==1?Lang.T("Власть и название страны меняются при завершении фокуса выбора. Оставьте название страны или партии пустым, чтобы сохранить текущее. Цвет карты можно настроить отдельно.","The government and country name change when you complete the choice focus. Leave a field empty to keep its in-game name. You can set the map color separately."):Lang.T("Если у пути есть лидер, он придёт к власти при завершении фокуса выбора. Для пути без лидера смена власти происходит в финале. Пустое название страны или партии сохранит игровое название. Анархизм относится к нейтралитету.","A path leader takes office when you complete the choice focus. Without a leader, the government changes at the end of domestic politics. Leave a country or party name empty to keep its in-game name. Anarchism counts as non-aligned."),21,next,697,71,14,false,Theme.Soft);
            var ok=Theme.Button(this,Lang.T("Применить","Apply"),568,next+90,150,38,true);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),428,next+90,131,38);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            ok.Click+=delegate{
                try{
                    remember();
                    var first=read(0);
                    var q=new Plan{Title=Plan.Clean(title.Text,85),Paths=p.Paths,Regime=first.Regime,NewName=Plan.Clean(first.NewName,80,true),Party=Plan.Clean(first.Party,75,true)};
                    for(int i=1;i<p.Paths;i++){
                        var o=read(i);
                        q.Alternatives.Add(new Outcome{Regime=o.Regime,NewName=o.NewName,Party=o.Party});
                    }
                    q.Chief=p.Chief;q.OtherLeaders=p.OtherLeaders;
                    Separate.CheckOutcomes(q);
                    p.Title=q.Title;p.Regime=q.Regime;p.Party=q.Party;p.NewName=q.NewName;p.Alternatives=q.Alternatives;
                    DialogResult=DialogResult.OK;
                }catch(Exception e){MessageBox.Show(this,Lang.Clean(e.Message),Lang.T("Проверьте параметры","Check path settings"));}
            };
        }
    }
}
