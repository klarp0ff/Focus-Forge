using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Forge {
    internal sealed class OptionsDialog : PaintedDialog {
        internal bool LeaderOn { get; private set; }
        internal bool WebOn { get; private set; }
        internal bool PortraitOn { get; private set; }

        // Keep native checkbox semantics, tab navigation and Space activation.
        sealed class Option : CheckBox {
            public string Detail;
            public Option(){
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
                AutoSize=false;TabStop=true;Font=Theme.F(16,true);UseMnemonic=false;
                BackColor=Theme.Panel;Cursor=Cursors.Hand;
            }
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;
                Skin.Header(g,ClientRectangle);
                var box=new Rectangle(13,9,20,20);
                using(var fill=new SolidBrush(Theme.Block))g.FillRectangle(fill,box);
                using(var edge=new Pen(!Enabled?Theme.Edge:Checked?Theme.Gold:Theme.Soft))
                    g.DrawRectangle(edge,box);
                if(Checked)using(var mark=new Pen(Theme.Mint,2.6f))
                    g.DrawLines(mark,new[]{new Point(17,19),new Point(22,24),new Point(30,14)});
                var label=new Rectangle(45,0,Width-310,Height);
                if(!Enabled || !Skin.Caption(g,Text,label,18,false))
                    Theme.Text(g,Text,label,Font,Enabled?Theme.Ink:Theme.Sub);
                using(var small=Theme.F(14,true))
                    TextRenderer.DrawText(g,Detail,small,new Rectangle(Width-266,0,250,Height),
                        Enabled?Theme.Gold:Theme.Soft,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
                        TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
                if(Focused&&ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-4),Theme.Gold,Theme.Block);
            }
            protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
        }

        Option AddOption(int y,string title,string hint,string text){
            var panel=new MetalPanel("row");
            panel.SetBounds(18,y,606,102);Controls.Add(panel);
            var toggle=new Option{Text=title,AccessibleName=title,AccessibleDescription=text,Detail=hint};
            toggle.SetBounds(0,0,panel.Width,38);panel.Controls.Add(toggle);
            var note=Theme.Label(panel,text,16,40,574,56,14,false,Theme.Soft);
            note.Click+=delegate{if(toggle.Enabled){toggle.Focus();toggle.Checked=!toggle.Checked;}};
            return toggle;
        }

        public OptionsDialog(int provider,bool leader,bool web,bool portrait){
            Text=Lang.T("Параметры генерации","Generation settings");
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=MinimizeBox=false;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(642,450);BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            bool router=provider==2;
            string service=provider>=0&&provider<Ai.Providers.Length?Ai.Providers[provider]:"";
            Theme.Label(this,Lang.T("Дополнения к сценарию   /   ","Scenario options   /   ")+service,18,10,606,36,20,true).TextAlign=ContentAlignment.MiddleCenter;
            var chief=AddOption(53,Lang.T("Вымышленный лидер","Fictional leader"),Lang.T("Все провайдеры","All providers"),
                Lang.T("Модель придумает взрослого персонажа и его биографию. В дереве с развилками лидер получит власть при выборе его фокуса. В классическом режиме смена власти привязана к политическому фокусу.","The model writes an adult character and biography. The leader takes office at the path choice or at the government change focus in classic mode."));
            var search=AddOption(161,Lang.T("Историческая справка","Historical background"),router?Lang.T("Поиск в интернете","Web search"):Lang.T("Только OpenRouter","OpenRouter only"),
                Lang.T("OpenRouter передаст сценарий поисковой системе. Поиск стоит $0,005 плюс оплата токенов. Справку и источники можно будет прочитать в редакторе.","OpenRouter shares your scenario with a search engine. Search costs $0.005 plus tokens. The editor displays the summary and sources."));
            var image=AddOption(269,Lang.T("Портрет лидера","Leader portrait"),"",
                Lang.T("FLUX.2 Klein создаст портрет примерно за $0,014. Редактор зарезервирует $0,02 из лимита. Для портрета нужен вымышленный лидер.","FLUX.2 Klein creates a portrait for about $0.014. The editor reserves $0.02 of your limit. Requires a fictional leader."));
            chief.Checked=leader;
            search.Enabled=router;search.Checked=router&&web;
            Action update=delegate{
                image.Enabled=router&&chief.Checked;
                if(!image.Enabled)image.Checked=false;
                image.Detail=!router?Lang.T("Только OpenRouter","OpenRouter only"):!chief.Checked?Lang.T("Сначала включите лидера","Enable a leader first"):"FLUX.2 Klein";
                image.Invalidate();
            };
            chief.CheckedChanged+=delegate{update();};
            update();image.Checked=image.Enabled&&portrait;
            Theme.Label(this,Lang.T("Запросы начнутся при генерации дерева.","Requests start when you generate the tree."),22,385,306,44,13,false,Theme.Sub);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),345,387,123,40);
            var ok=Theme.Button(this,Lang.T("Применить","Apply"),476,387,146,40,true);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;AcceptButton=ok;
            ok.Click+=delegate{
                LeaderOn=chief.Checked;WebOn=router&&search.Checked;
                PortraitOn=LeaderOn&&router&&image.Checked;
                DialogResult=DialogResult.OK;
            };
        }
    }

    internal sealed class BriefDialog : PaintedDialog {
        Bitmap preview;
        PictureBox photo;

        void Header(string title,int y){
            var strip=new MetalPanel("bar");
            strip.SetBounds(18,y,666,34);Controls.Add(strip);
            Theme.Label(strip,title,14,0,638,34,17,true);
        }
        internal bool Changed;
        TextBox Body(string content,int x,int y,int w,int h,string name){
            var body=Theme.Input(this,"",x,y,w,h,true);
            body.ReadOnly=true;body.WordWrap=true;body.ScrollBars=ScrollBars.Vertical;
            body.ForeColor=Theme.Soft;body.BackColor=Theme.Block;
            body.AccessibleName=name;
            body.Text=(content??"").Replace("\r\n","\n").Replace('\r','\n').Replace("\n",Environment.NewLine);
            body.Select(0,0);
            body.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Control&&e.KeyCode==Keys.A){body.SelectAll();e.SuppressKeyPress=true;}
            };
            return body;
        }

        public BriefDialog(Plan p){
            Text=Lang.T("Материалы сценария   /   ","Scenario notes   /   ")+Lang.Country(p.Tag);
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=MinimizeBox=false;AutoScaleMode=AutoScaleMode.None;
            BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            bool chief=p.Chief!=null;
            bool research=!String.IsNullOrWhiteSpace(p.Research);
            string sources=p.Sources==null?"":String.Join(Environment.NewLine,p.Sources.Where(s=>!String.IsNullOrWhiteSpace(s)));
            bool refs=sources.Length!=0;
            int height=chief?(research||refs?603:344):(research||refs?458:180);
            ClientSize=new Size(702,height);
            int y=16;TextBox leaderName=null,bio=null;
            if(chief){
                Header(Lang.T("Вымышленный лидер   /   Первый путь","Fictional leader   /   First path"),y);
                y+=37;
                bool failed=false;
                if(p.Chief.HasImage){
                    try{preview=p.Chief.Preview();}
                    catch(ArgumentException){failed=true;}
                    catch(InvalidDataException){failed=true;}
                    catch(System.Runtime.InteropServices.ExternalException){failed=true;}
                    catch(OutOfMemoryException){failed=true;}
                }
                int x=18;
                if(preview!=null){
                    var frame=new MetalPanel("field");frame.SetBounds(18,y,164,215);Controls.Add(frame);
                    photo=new PictureBox{Image=preview,BackColor=Theme.Block,SizeMode=PictureBoxSizeMode.Zoom,
                        AccessibleName=Lang.T("Портрет лидера","Leader portrait"),TabStop=false};
                    photo.SetBounds(6,6,152,203);frame.Controls.Add(photo);
                    x=191;
                }
                string summary=p.Chief.Bio??"";
                leaderName=Theme.Input(this,p.Chief.Name,x,y+3,684-x,42);
                leaderName.AccessibleName=Lang.T("Имя лидера","Leader name");leaderName.ForeColor=Theme.Gold;leaderName.MaxLength=60;
                bio=Body(summary,x,y+52,684-x,163,Lang.T("Биография","Biography"));
                bio.MaxLength=400;bio.ReadOnly=false;bio.BackColor=Theme.Block;
                if(failed)Text+=Lang.T("   ·   Не удалось прочитать портрет","   ·   Portrait could not be loaded");
                y+=223;
            }
            int bottom=height-68;
            if(research){
                Header(Lang.T("Историческая справка","Historical background"),y);y+=36;
                int h=bottom-y-(refs?(chief?128:164):0);
                Body(p.Research,18,y,666,h,Lang.T("Историческая справка","Historical background"));
                y+=h+6;
            }
            if(refs){
                Header(Lang.T("Источники","Sources"),y);y+=36;
                Body(sources,18,y,666,bottom-y,Lang.T("Источники","Sources"));
            }
            if(chief){
                Theme.Label(this,Lang.T("Имя и биографию можно править. Упоминания в текстах фокусов сохранятся.","Edit the name and biography here. Focus text stays unchanged."),22,height-62,366,48,13,false,Theme.Soft);
                var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),397,height-57,125,38);
                cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
                var apply=Theme.Button(this,Lang.T("Применить","Apply"),534,height-57,147,38,true);
                apply.Click+=delegate{
                    try{
                        string n=Plan.Clean(leaderName.Text,60),b=Plan.Clean(bio.Text,400);
                        Changed=n!=p.Chief.Name||b!=p.Chief.Bio;
                        p.Chief.Name=n;p.Chief.Bio=b;DialogResult=DialogResult.OK;
                    }catch(InvalidDataException ex){MessageBox.Show(this,Lang.Clean(ex.Message),Lang.T("Проверьте имя и биографию","Check the name and biography"));}
                };
                ActiveControl=apply;
            }else{
                if(!research&&!refs)
                    Theme.Label(this,Lang.T("В этом сценарии пока нет биографии или исторической справки.","This scenario has no biography or background notes yet."),26,22,650,65,16,true);
                else Theme.Label(this,Lang.T("Выделите текст и нажмите Ctrl+C, чтобы скопировать его.","Select text and press Ctrl+C to copy."),23,height-56,484,36,13,false,Theme.Sub);
                var close=Theme.Button(this,Lang.T("Закрыть","Close"),534,height-57,147,38,true);
                close.DialogResult=DialogResult.OK;CancelButton=AcceptButton=close;
                ActiveControl=close;
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing && preview!=null){
                if(photo!=null)photo.Image=null;
                preview.Dispose();preview=null;
            }
            base.Dispose(disposing);
        }
    }
}
