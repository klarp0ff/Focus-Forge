using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Forge {
    internal sealed class MechanicsDialog : PaintedDialog {
        readonly Plan plan;
        readonly string tag;
        readonly MechanicOptions options;
        readonly HashSet<string> candidates=new HashSet<string>();
        readonly Dictionary<string,string> labels;
        readonly List<string> shown=new List<string>();
        readonly CheckBox create,chain,hide;
        readonly CheckedListBox list,hidden;
        readonly TextBox filter;
        readonly Label count;
        readonly MetalPanel setup,review;
        readonly Button settings,project;
        readonly CheckBox keep;
        bool populating;
        public bool ProjectChanged {get;private set;}
        static CheckedListBox Box(Control parent,int x,int y,int width,int height){
            var box=new CheckedListBox{CheckOnClick=true,IntegralHeight=false,BackColor=Theme.Block,ForeColor=Theme.Ink,
                BorderStyle=BorderStyle.FixedSingle,Font=Theme.F(15),HorizontalScrollbar=true};
            box.SetBounds(x,y,width,height);parent.Controls.Add(box);return box;
        }
        static CheckBox Toggle(Control p,string title,int x,int y,int width){
            var b=new CheckBox{Text=title,AccessibleName=title,Font=Theme.F(16,true),UseMnemonic=false,
                BackColor=Color.Transparent,ForeColor=Theme.Ink,Cursor=Cursors.Hand};
            b.SetBounds(x,y,width,29);p.Controls.Add(b);return b;
        }
        public static string Summary(Plan p){
            if(p==null||p.Mechanics==null)return "";
            var m=p.Mechanics;
            if(m.Hidden.Count+m.Items.Count==0)return "";
            string message=m.Items.Count==0||m.Disabled?"":Lang.T("Решений в категории '","Decisions in category '")+m.Title+"' - "+m.Items.Count+".";
            if(m.Hidden.Count>0){
                var labels=Decisions.Catalog(p.Tag);
                message+=Lang.T("\nДля ","\nFor ")+p.Tag+Lang.T(" будут скрыты "," the mod will hide ")+m.Hidden.Count+Lang.T(" элементов.\n"," entries.\n")+
                    String.Join("\n",m.Hidden.Take(5).Select(id=>labels.ContainsKey(id)?labels[id]:id))+
                    (m.Hidden.Count>5?Lang.T("\nОстальные перечислены в 'Решения и механики' → 'Проект'.","\nSee the remaining entries on the Project tab in Decisions and mechanics."):"")+
                    Lang.T("\nМод заменит локальные версии затронутых скриптов. Возможен конфликт с другими модами решений.","\nThe mod will override the affected scripts. Other decision mods may conflict.");
            }
            return message.Trim();
        }
        void SelectPage(bool second){
            review.Visible=second;setup.Visible=!second;
            ((GameButton)settings).Primary=!second;((GameButton)project).Primary=second;
            settings.Invalidate();project.Invalidate();
        }
        void UpdateControls(){
            chain.Enabled=create.Checked;
            list.Enabled=filter.Enabled=hide.Checked&&labels.Count!=0;
            count.Text=labels.Count==0?Lang.T("Список недоступен","List unavailable"):(Lang.T("Разрешено  ","Allowed  ")+candidates.Count+" / "+labels.Count);
            count.ForeColor=candidates.Count>100?Theme.Gold:Theme.Soft;
        }
        void Fill(){
            string term=filter.Text.Trim();
            populating=true;list.BeginUpdate();
            try{
                list.Items.Clear();shown.Clear();
                foreach(var e in labels.OrderByDescending(item=>candidates.Contains(item.Key)).ThenBy(item=>item.Value)){
                    if(term.Length>0&&(e.Value+" "+e.Key).IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
                    shown.Add(e.Key);list.Items.Add(e.Value+(e.Value.EndsWith(e.Key)?"":"    ·    "+e.Key),candidates.Contains(e.Key));
                }
            }finally{list.EndUpdate();populating=false;}
            UpdateControls();
        }
        public MechanicsDialog(Plan p,MechanicOptions options,string selectedTag=null){
            this.plan=p;this.options=options;
            tag=selectedTag??(p==null?null:p.Tag);
            labels=Decisions.Catalog(tag);
            if(options.Tag==tag)foreach(string id in options.Allowed)if(labels.ContainsKey(id))candidates.Add(id);
            Text=Lang.T("Решения и механики","Decisions and mechanics");
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MinimizeBox=MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(770,595);BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            settings=Theme.Button(this,Lang.T("Следующая генерация","Next generation")+(tag==null?"":"   ·   "+tag),17,16,365,40,true);
            project=Theme.Button(this,Lang.T("Проект","Project")+(p==null?"":"   ·   "+p.Tag),388,16,365,40);
            project.Enabled=p!=null;
            setup=new MetalPanel("row");setup.SetBounds(18,63,734,459);Controls.Add(setup);
            review=new MetalPanel("row");review.SetBounds(18,63,734,459);Controls.Add(review);
            settings.Click+=delegate{SelectPage(false);};
            project.Click+=delegate{SelectPage(true);};
            create=Toggle(setup,Lang.T("Создать категорию и решения","Create a category and decisions"),16,10,700);
            Theme.Label(setup,Lang.T("ИИ придумает названия, стоимость в политической власти и награды.","The AI will suggest titles, political power costs and rewards."),36,37,681,24,14,false,Theme.Soft);
            chain=Toggle(setup,Lang.T("Связать решения между собой и с фокусами","Link decisions to other decisions and focuses"),36,66,680);
            Theme.Label(setup,Lang.T("Например, после съезда откроется сбор средств. Его можно повторять каждые 60 дней.","For example, a congress could unlock a fundraiser that can run every 60 days."),56,94,666,25,14,false,Theme.Soft);
            Theme.Line(setup,17,125,700);
            hide=Toggle(setup,Lang.T("Разрешить ИИ скрывать решения и категории","Allow the AI to hide decisions and categories"),16,133,700);
            Theme.Label(setup,Lang.T("ИИ выбирает только среди отмеченных пунктов. Проверь результат на вкладке 'Проект'.\nСкрытие действует для этой страны. Моды, меняющие те же файлы, могут конфликтовать.","The AI can only choose checked entries. Review its choices on the Project tab.\nHiding applies to this country. Other mods that edit the same files may conflict."),36,161,682,44,14,false,Theme.Soft);
            Theme.Label(setup,Lang.T("Поиск","Search"),18,214,58,32,14,true);
            filter=Theme.Input(setup,"",82,213,416,33);
            count=Theme.Label(setup,"",501,213,213,33,14,true,Theme.Soft);
            count.TextAlign=ContentAlignment.MiddleRight;
            list=Box(setup,18,253,698,187);
            list.AccessibleName=Lang.T("Что ИИ может скрыть","What the AI can hide");
            if(labels.Count==0)list.Items.Add(Lang.T("Выберите страну и проверьте доступ к файлам HOI4.","Select a country and check access to the HOI4 files."));
            create.Checked=options.Create;chain.Checked=options.Chain;hide.Checked=options.Hide;
            create.CheckedChanged+=delegate{UpdateControls();};hide.CheckedChanged+=delegate{UpdateControls();};
            filter.TextChanged+=delegate{Fill();};
            list.ItemCheck+=delegate(object sender,ItemCheckEventArgs e){
                if(populating||e.Index<0||e.Index>=shown.Count)return;
                if(e.NewValue==CheckState.Checked)candidates.Add(shown[e.Index]);else candidates.Remove(shown[e.Index]);
                UpdateControls();
            };
            if(labels.Count!=0)Fill();else UpdateControls();

            var m=p==null?new DecisionPack():p.Mechanics;
            keep=Toggle(review,m.Items.Count==0?Lang.T("Новых решений в проекте нет","No new decisions in this project"):Lang.T("Включить категорию '","Enable category '")+m.Title+"'",16,10,696);
            keep.Enabled=m.Items.Count>0;keep.Checked=keep.Enabled&&!m.Disabled;
            var items=new ListBox{IntegralHeight=false,BackColor=Theme.Block,ForeColor=Theme.Ink,Font=Theme.F(15),
                BorderStyle=BorderStyle.FixedSingle,HorizontalScrollbar=true};
            items.SetBounds(18,45,698,104);review.Controls.Add(items);
            foreach(var c in m.Items)items.Items.Add((items.Items.Count+1)+".  "+c.Title+"   ·   "+c.Power+Lang.T(" ПВ   ·   "," PP   ·   ")+Decisions.Describe(c.Effect));
            var detail=Theme.Input(review,"",18,157,698,101,true);
            detail.ReadOnly=true;detail.ScrollBars=ScrollBars.Vertical;
            items.SelectedIndexChanged+=delegate{
                if(items.SelectedIndex<0)return;
                var c=m.Items[items.SelectedIndex];
                detail.Text=c.Desc+Environment.NewLine+(c.Cooldown==0?Lang.T("Однократно","Once"):Lang.T("Повтор через ","Repeat after ")+c.Cooldown+Lang.T(" дн."," days"))+
                    (c.Requires>0?Lang.T("  ·  После решения № ","  ·  After decision #")+c.Requires:"")+(c.Unlock>0?Lang.T("  ·  После фокуса '","  ·  After focus '")+plan.Nodes[c.Unlock-1].Name+"'":"");
            };
            if(m.Items.Count>0)items.SelectedIndex=0;
            else detail.Text=Lang.T("Новые решения появятся после генерации с включённым созданием категории.","To add new decisions, enable category creation before generating a tree.");
            var choices=m.Hidden.Concat(m.Restored).ToArray();
            var hiddenCount=Theme.Label(review,Lang.T("Скрыть в игре   ·   ","Hide in game   ·   ")+m.Hidden.Count,18,266,696,29,16,true,Theme.Gold);
            hidden=Box(review,18,298,698,108);
            var projectLabels=choices.Length>0?Decisions.Catalog(p.Tag):labels;
            foreach(string id in choices)hidden.Items.Add(projectLabels.ContainsKey(id)?projectLabels[id]+"   ·   "+id:id,m.Hidden.Contains(id));
            hidden.ItemCheck+=delegate(object src,ItemCheckEventArgs e){
                hiddenCount.Text=Lang.T("Скрыть в игре   ·   ","Hide in game   ·   ")+(hidden.CheckedItems.Count+(e.NewValue==CheckState.Checked?1:-1));
            };
            Theme.Label(review,Lang.T("Сними отметку, чтобы вернуть пункт. Изменения вступят в силу после установки проекта.","Uncheck an entry to restore it. Changes take effect after installing the project."),18,412,700,34,14,false,Theme.Soft);
            SelectPage(p!=null&&(m.Items.Count+choices.Length)>0);
            Theme.Label(this,Lang.T("При включении - один дополнительный запрос.\nЕго стоимость входит в прогноз.","Enabling these options adds one request.\nThe cost estimate includes this request."),23,532,405,48,14,false,Theme.Soft);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),445,536,135,40);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            var apply=Theme.Button(this,Lang.T("Применить","Apply"),588,536,163,40,true);AcceptButton=apply;
            apply.Click+=delegate{
                if(hide.Checked&&(candidates.Count==0||candidates.Count>100)){
                    SelectPage(false);
                    MessageBox.Show(this,Lang.T("Отметьте от 1 до 100 пунктов или отключите скрытие.","Select 1-100 entries or disable hiding."),Lang.T("Решения и механики","Decisions and mechanics"),MessageBoxButtons.OK,MessageBoxIcon.Information);
                    return;
                }
                options.Tag=tag;options.Create=create.Checked;options.Chain=create.Checked&&chain.Checked;
                options.Hide=hide.Checked;options.Allowed=candidates.OrderBy(s=>s,StringComparer.Ordinal).ToList();
                if(plan!=null){
                    if(m.Items.Count>0&&m.Disabled==keep.Checked){m.Disabled=!keep.Checked;ProjectChanged=true;}
                    var selected=choices.Where((id,i)=>hidden.GetItemChecked(i)).ToList();
                    if(!m.Hidden.SequenceEqual(selected)){
                        m.Hidden=selected;m.Restored=choices.Except(selected).ToList();ProjectChanged=true;
                    }
                }
                DialogResult=DialogResult.OK;
            };
        }
    }
}
