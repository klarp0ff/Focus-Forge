using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;

namespace Forge {
    internal sealed class BookmarkDialog:PaintedDialog {
        readonly Plan plan;
        readonly int[] suggested;
        readonly ComboBox[] slots=new ComboBox[3];
        readonly MetalPanel preview;
        readonly Label note;
        readonly CheckBox enabled;
        readonly Button reset,apply;
        readonly ToolTip tips=new ToolTip{AutoPopDelay=12000};
        readonly string unavailable;
        bool automatic,updating;
        public bool ProjectChanged {get;private set;}

        internal BookmarkDialog(Plan p){
            plan=p;
            suggested=Bookmarks.Auto(p);
            unavailable=Bookmarks.Status(p);
            automatic=p.PreviewIds==null||p.PreviewIds.Count==0;
            Text=Lang.T("Выбор страны","Country selection")+"   /   "+p.Tag+"   /   1936";
            FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;
            MinimizeBox=MaximizeBox=false;
            AutoScaleMode=AutoScaleMode.None;
            BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            AutoScroll=true;ClientSize=AutoScrollMinSize=new Size(668,526);
            var title=Theme.Label(this,Lang.Country(p.Tag)+Lang.T("   ·   Фокусы на экране выбора страны","   ·   Focuses on the country selection screen"),
                17,11,634,35,18,true);
            title.TextAlign=ContentAlignment.MiddleCenter;
            preview=new MetalPanel("row");
            preview.SetBounds(18,53,632,154);Controls.Add(preview);
            preview.Paint+=DrawPreview;
            preview.MouseClick+=delegate(object sender,MouseEventArgs e){
                if(e.Button!=MouseButtons.Left||!enabled.Checked)return;
                var box=slots[Math.Min(2,Math.Max(0,3*e.X/preview.ClientSize.Width))];
                box.Focus();box.DroppedDown=true;
            };
            enabled=new CheckBox{Checked=!p.PreviewDisabled,
                Text=Lang.T("Показывать фокусы проекта в 1936 году","Show project focuses in the 1936 scenario"),
                BackColor=Color.Transparent,ForeColor=Theme.Ink,Cursor=Cursors.Hand,
                UseMnemonic=false,Font=Theme.F(15,true)};
            enabled.SetBounds(26,214,442,33);Controls.Add(enabled);
            reset=Theme.Button(this,Lang.T("Автоподбор","Auto-select"),478,212,172,37);
            var names=p.Nodes.Select((f,i)=>(i+1)+".  "+f.Name).ToArray();
            string[] labels={Lang.T("Слева","Left"),Lang.T("В центре","Center"),Lang.T("Справа","Right")};
            for(int i=0;i<3;i++){
                int y=257+i*42;
                Theme.Label(this,labels[i],27,y,116,34,15,true);
                var box=slots[i]=Theme.List(this,names,147,y,500,(automatic?suggested[i]:p.PreviewIds[i])-1);
                box.AccessibleName=labels[i];box.DropDownWidth=537;
                box.SelectedIndexChanged+=delegate{if(!updating){automatic=false;RefreshPreview();}};
            }
            note=Theme.Label(this,"",27,383,614,71,14,false,Theme.Soft);
            Theme.Line(this,20,456,628);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),343,469,135,39);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            apply=Theme.Button(this,Lang.T("Применить","Apply"),485,469,165,39,true);
            apply.Click+=delegate{Save();};
            reset.Click+=delegate{
                updating=true;
                try{for(int i=0;i<3;i++)slots[i].SelectedIndex=suggested[i]-1;}
                finally{updating=false;}
                automatic=true;RefreshPreview();
            };
            enabled.CheckedChanged+=delegate{RefreshPreview();};
            tips.SetToolTip(reset,Lang.T("Сбросить выбор. Редактор сам подберёт три фокуса при установке.",
                "Reset the selection. The editor will choose three focuses when you install the project."));
            RefreshPreview();
        }

        protected override void OnLoad(EventArgs e){
            base.OnLoad(e);
            var area=Screen.FromControl(Owner??this).WorkingArea;
            if(Width>area.Width||Height>area.Height){
                Size=new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
                Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            }
        }
        void DrawPreview(object sender,PaintEventArgs e){
            var g=e.Graphics;
            int width=preview.ClientSize.Width/3;
            for(int i=0;i<3;i++){
                int n=slots[i].SelectedIndex;
                if(n<0)continue;
                var node=plan.Nodes[n];
                int x=1+i*width;
                var icon=new Rectangle(x+(width-106)/2,7,106,94);
                if(!Skin.Sprite(g,ModWriter.PreviewIcon(node),icon))
                    Theme.Logo(g,icon.X+20,icon.Y+13,66);
                Theme.Text(g,node.Name,new Rectangle(x+7,101,width-14,44),Font,Theme.Ink,true,true);
            }
            if(!enabled.Checked){
                using(var shade=new SolidBrush(Color.FromArgb(178,Theme.Dark)))
                    g.FillRectangle(shade,Rectangle.Inflate(preview.ClientRectangle,-5,-5));
                Theme.Text(g,Lang.T("Используется список игры","Using the game's list"),
                    preview.ClientRectangle,enabled.Font,Theme.Ink,true);
            }
        }
        bool DistinctSelection(){
            return slots.All(b=>b.SelectedIndex>=0)&&slots.Select(b=>b.SelectedIndex).Distinct().Count()==3;
        }
        void RefreshPreview(){
            bool on=enabled.Checked;
            foreach(var box in slots){
                box.Enabled=on;tips.SetToolTip(box,box.Text);
            }
            reset.Enabled=on;((GameButton)reset).Primary=on&&automatic;reset.Invalidate();
            preview.Cursor=on?Cursors.Hand:Cursors.Default;
            preview.Invalidate();
            apply.Enabled=!on||DistinctSelection();
            note.ForeColor=Theme.Gold;
            if(!on)note.Text=Lang.T("Останется список из игры. Если в дереве нет исходных фокусов, их значки могут пропасть с экрана выбора страны.",
                "The game keeps its own list. Icons may disappear from country selection if their original focuses are missing in this tree.");
            else if(!apply.Enabled)note.Text=Lang.T("Выберите три разных фокуса или нажмите 'Автоподбор'.",
                "Choose three different focuses or click 'Auto-select'.");
            else if(!String.IsNullOrEmpty(unavailable))note.Text=unavailable;
            else if(slots.Select(b=>ModWriter.PreviewIcon(plan.Nodes[b.SelectedIndex])).Distinct().Count()<3)
                note.Text=Lang.T("У разных фокусов одинаковые значки. Если хотите их заменить, откройте нужный фокус в редакторе дерева.",
                    "Some focuses share an icon. To change one, open that focus in the tree editor.");
            else {
                note.ForeColor=Theme.Soft;
                note.Text=Lang.T("Нажмите на значок или выберите фокус из списка. Порядок значков изменится после установки проекта. Связи и награды сохранятся.",
                    "Click an icon or choose a focus from the list. Install the project to update the display order. Prerequisites and rewards stay the same.");
            }
            tips.SetToolTip(note,note.Text);
        }
        void Save(){
            if(!apply.Enabled)return;
            var ids=automatic||!DistinctSelection()?new List<int>():slots.Select(b=>b.SelectedIndex+1).ToList();
            ProjectChanged=plan.PreviewDisabled==enabled.Checked||!(plan.PreviewIds??new List<int>()).SequenceEqual(ids);
            if(ProjectChanged){plan.PreviewIds=ids;plan.PreviewDisabled=!enabled.Checked;}
            DialogResult=DialogResult.OK;
        }
        protected override void Dispose(bool disposing){
            if(disposing&&!IsDisposed)tips.Dispose();
            base.Dispose(disposing);
        }
    }
}
