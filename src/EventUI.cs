using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Forge {
    internal sealed class EventDialog : PaintedDialog {
        readonly Plan plan;
        readonly EventOptions options;
        readonly EventPack draft;
        readonly Dictionary<int,PathFlag> flags;
        readonly Button[] tabs=new Button[3];
        readonly MetalPanel[] pages=new MetalPanel[3];
        readonly ToolTip tips=new ToolTip{AutoPopDelay=15000};
        readonly Label footer;
        CheckBox domestic,world,suggestFlags,webImages,enabled;
        ComboBox events,focus,kind,effect,paths;
        Button add,remove;
        TextBox title,desc,answer,photoQuery,flagQuery;
        Label count,identity,empty;
        MetalPanel editor;
        ArtView photo,flag;
        int page,selected=-1,route=-1;
        bool changing;
        public bool ProjectChanged {get;private set;}

        static CheckBox Toggle(Control p,string caption,int x,int y,int width,bool value){
            var box=new CheckBox{Text=caption,AccessibleName=caption,Checked=value,BackColor=Color.Transparent,
                ForeColor=Theme.Ink,Cursor=Cursors.Hand,UseMnemonic=false,Font=Theme.F(15,true)};
            box.SetBounds(x,y,width,28);p.Controls.Add(box);return box;
        }
        static TextBox Field(Control p,string label,int x,int y,int width,int max,int height=35){
            Theme.Label(p,label,x+1,y,width,22,14,true);
            var box=Theme.Input(p,"",x,y+23,width,height,height>40);
            box.MaxLength=max;box.AccessibleName=label;
            if(box.Multiline){box.AcceptsReturn=true;box.ScrollBars=ScrollBars.Vertical;}
            return box;
        }
        static ComboBox List(Control p,string label,string[] values,int x,int y,int width){
            Theme.Label(p,label,x+1,y,width,22,14,true);
            var list=Theme.List(p,values,x,y+23,width,values.Length==0?-1:0);
            list.AccessibleName=label;return list;
        }
        static void SetTab(Button b,bool current){
            ((GameButton)b).Primary=current;b.Invalidate();
        }
        public EventDialog(Plan p,EventOptions settings){
            plan=p;options=settings;
            // Only own a draft of the objects this dialog can modify. Layouts, leaders
            // and existing project art remain untouched on Cancel or validation errors.
            var json=Plan.Json();
            draft=p==null||p.Events==null?new EventPack():json.Deserialize<EventPack>(json.Serialize(p.Events));
            if(draft.Items==null)draft.Items=new List<StoryEvent>();
            flags=p==null||p.Flags==null?new Dictionary<int,PathFlag>():
                json.Deserialize<List<PathFlag>>(json.Serialize(p.Flags)).ToDictionary(f=>f.Path);
            Text=Lang.T("События и флаги","Events and flags")+(p==null?"":"   /   "+Lang.Country(p.Tag));
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MinimizeBox=MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
            BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            AutoScroll=true;ClientSize=AutoScrollMinSize=new Size(802,606);
            footer=Theme.Label(this,"",22,542,436,51,14,false,Theme.Soft);
            for(int i=0;i<tabs.Length;i++){
                int n=i;
                tabs[i]=Theme.Button(this,"",16+i*259,14,252,40);
                tabs[i].Enabled=i==0||p!=null;
                tabs[i].Click+=delegate{SelectPage(n);};
                var pane=new MetalPanel("row");pane.SetBounds(16,60,770,474);pane.Visible=false;
                Controls.Add(pane);pages[i]=pane;
            }
            BuildSetup(pages[0]);
            if(p!=null){BuildEvents(pages[1]);BuildFlags(pages[2]);}
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),475,548,139,40);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            var apply=Theme.Button(this,Lang.T("Применить","Apply"),621,548,165,40,true);
            apply.Click+=delegate{Save();};
            SelectPage(p==null?0:draft.Items.Count>0?1:flags.Count>0?2:0);
        }
        protected override void OnLoad(EventArgs e){
            base.OnLoad(e);
            var space=Screen.FromControl(Owner??this).WorkingArea;
            if(Width>space.Width||Height>space.Height){
                Size=new Size(Math.Min(Width,space.Width),Math.Min(Height,space.Height));
                Location=new Point(space.Left+(space.Width-Width)/2,space.Top+(space.Height-Height)/2);
            }
        }
        internal void SelectPage(int n){
            if(n<0||n>=pages.Length||!tabs[n].Enabled)return;
            page=n;
            for(int i=0;i<pages.Length;i++){pages[i].Visible=i==n;SetTab(tabs[i],i==n);}
            UpdateStatus();
        }
        void UpdateStatus(){
            tabs[0].Text=Lang.T("Следующая генерация","Next generation");
            tabs[1].Text=Lang.T("События","Events")+(plan==null?"":"   ·   "+draft.Items.Count);
            tabs[2].Text=Lang.T("Флаги","Flags")+(plan==null?"":"   ·   "+flags.Values.Count(f=>f.Art!=null&&f.Art.HasImage)+" / "+Math.Max(1,plan.Paths));
            bool any=domestic.Checked||world.Checked||suggestFlags.Checked;
            webImages.Enabled=any;
            if(!any)webImages.Checked=false;
            footer.Text=page==0?(any?Lang.T("Один дополнительный запрос к модели. Его стоимость входит в прогноз.",
                    "One extra model request. The cost estimate includes this request."):
                    Lang.T("Все дополнительные запросы для событий и флагов выключены.","All additional requests for events and flags are off.")):
                page==1?Lang.T("Эффект получает только страна, которая завершила фокус.","Only the country completing the focus receives the effect."):
                    Lang.T("У каждого пути свой флаг. Установите проект, чтобы увидеть его в игре.","Each path has its own flag. Install the project to see it in the game.");
            tips.SetToolTip(footer,footer.Text);
        }
        void BuildSetup(Control p){
            Theme.Label(p,Lang.T("Что добавить к следующему дереву","Include in the next tree"),20,12,726,31,18,true);
            domestic=Toggle(p,Lang.T("Внутренние события","Domestic events"),22,56,718,options.Domestic);
            Theme.Label(p,Lang.T("Событие увидит страна, завершившая фокус. ИИ подберёт текст, ответ и эффект.",
                "The country completing a focus sees the event. The AI suggests the story, response and effect."),45,83,698,38,14,false,Theme.Soft);
            world=Toggle(p,Lang.T("Мировые новости","World news"),22,130,718,options.World);
            Theme.Label(p,Lang.T("О важных событиях после завершения фокуса узнают и другие страны.",
                "Other countries will also see a news report when a key focus is completed."),45,157,698,38,14,false,Theme.Soft);
            suggestFlags=Toggle(p,Lang.T("Подобрать флаги для политических путей","Suggest flags for political paths"),22,204,718,options.Flags);
            Theme.Label(p,Lang.T("ИИ предложит запросы для поиска исторических флагов. Лимит подсказок на дерево - ",
                "The AI suggests historical flag searches. Maximum suggestions per tree - ")+EventAI.FlagLimit+".",45,231,698,38,14,false,Theme.Soft);
            Theme.Line(p,22,281,725);
            webImages=Toggle(p,Lang.T("Автоматически искать фото и флаги в Wikimedia Commons",
                "Automatically search Wikimedia Commons for photos and flags"),22,292,725,options.WebImages);
            Theme.Label(p,Lang.T("После генерации редактор отправит поисковые фразы ИИ в Wikimedia Commons и загрузит доступные изображения. Проверьте результаты перед установкой.",
                "After generation the editor sends the AI's search terms to Wikimedia Commons and downloads available images. Check the results before installation."),45,322,698,51,14,false,Theme.Gold);
            Theme.Line(p,22,385,725);
            Theme.Label(p,Lang.T("Откройте дерево для редактирования событий и флагов. Можно выбрать другой снимок, загрузить свой файл или убрать изображение.",
                "Open a project to edit events and flags. You can pick another photo, use a local file or remove an image."),23,395,721,64,14,false,Theme.Soft);
            EventHandler change=delegate{UpdateStatus();};
            domestic.CheckedChanged+=change;world.CheckedChanged+=change;suggestFlags.CheckedChanged+=change;
        }
        void BuildEvents(Control p){
            events=Theme.List(p,new string[0],14,13,469,-1);
            events.AccessibleName=Lang.T("Событие для редактирования","Event to edit");
            add=Theme.Button(p,Lang.T("Добавить","Add"),493,10,128,37);
            remove=Theme.Button(p,Lang.T("Удалить","Delete"),628,10,128,37);
            empty=Theme.Label(p,Lang.T("В проекте пока нет событий. Нажмите 'Добавить', чтобы написать своё.",
                "No events in this project. Select 'Add' to write one."),51,168,668,91,16,false,Theme.Gold);
            empty.TextAlign=ContentAlignment.MiddleCenter;
            editor=new MetalPanel("row");editor.SetBounds(5,53,760,363);p.Controls.Add(editor);
            focus=List(editor,Lang.T("После завершения фокуса","After completing this focus"),
                plan.Nodes.Select((f,i)=>(i+1)+".  "+f.Name).ToArray(),10,6,467);
            kind=List(editor,Lang.T("Тип события","Event type"),new[]{Lang.T("Внутреннее событие","Domestic event"),
                Lang.T("Мировые новости","World news")},489,6,261);
            title=Field(editor,Lang.T("Заголовок","Headline"),10,68,467,80);
            desc=Field(editor,Lang.T("Текст события","Event text"),10,132,467,700,124);
            count=Theme.Label(editor,"",334,132,141,21,13,false,Theme.Sub);count.TextAlign=ContentAlignment.MiddleRight;
            desc.TextChanged+=delegate{count.Text=desc.TextLength+" / 700";};
            answer=Field(editor,Lang.T("Текст кнопки","Response"),10,286,226,90);
            effect=List(editor,Lang.T("Эффект","Effect"),StoryEvents.Effects.Select(k=>StoryEvents.EffectText(k)).ToArray(),246,286,231);
            photo=new ArtView(editor,489,68,261,120,false,tips);
            photoQuery=Field(editor,Lang.T("Запрос для фото","Photo search"),489,236,261,100);
            var file=Theme.Button(editor,Lang.T("Свой файл","Local file"),488,307,129,36);
            var search=Theme.Button(editor,Lang.T("Найти фото","Find photo"),621,307,130,36);
            file.Click+=delegate{PickArt(false,false);};
            search.Click+=delegate{PickArt(false,true);};
            photo.Remove.Click+=delegate{if(selected>=0){draft.Items[selected].Photo=null;photo.Show(null);}};
            Theme.Line(p,17,422,736);
            enabled=Toggle(p,Lang.T("Включить события","Enable events"),17,433,295,!draft.Disabled);
            var limit=Theme.Label(p,Lang.T("До 4 внутренних событий и 4 мировых новостей","Up to 4 domestic events and 4 world news stories"),314,433,438,27,13,false,Theme.Soft);
            limit.TextAlign=ContentAlignment.MiddleRight;
            events.SelectedIndexChanged+=delegate{
                if(changing||events.SelectedIndex<0||selected==events.SelectedIndex)return;
                StoreEvent();LoadEvent(events.SelectedIndex);
            };
            add.Click+=delegate{
                StoreEvent();
                if(draft.Items.Count>=8)return;
                bool news=draft.Items.Count(s=>!s.World)>=4;
                draft.Items.Add(new StoryEvent{World=news,Focus=1,Title="",Desc="",Option="",Effect="none",PhotoQuery=""});
                if(draft.Items.Count==1)enabled.Checked=true;
                FillEvents(draft.Items.Count-1);UpdateStatus();title.Focus();
            };
            remove.Click+=delegate{
                if(selected<0)return;
                draft.Items.RemoveAt(selected);
                FillEvents(Math.Min(selected,draft.Items.Count-1));UpdateStatus();
            };
            title.Leave+=delegate{StoreEvent();};
            FillEvents(draft.Items.Count>0?0:-1);
        }
        void FillEvents(int index){
            changing=true;
            try{
                events.Items.Clear();
                for(int i=0;i<draft.Items.Count;i++)events.Items.Add(Caption(i));
                events.SelectedIndex=index;
            }finally{changing=false;}
            add.Enabled=draft.Items.Count<8;
            remove.Enabled=events.Enabled=editor.Visible=enabled.Enabled=index>=0;
            empty.Visible=index<0;
            if(index<0){selected=-1;photo.Show(null);}
            else LoadEvent(index);
        }
        string Caption(int index){
            var t=draft.Items[index].Title;
            return (index+1)+".  "+(string.IsNullOrWhiteSpace(t)?Lang.T("Без названия","Untitled"):t);
        }
        void StoreEvent(){
            if(selected<0||changing)return;
            var item=draft.Items[selected];
            item.Focus=focus.SelectedIndex+1;item.World=kind.SelectedIndex==1;
            item.Title=title.Text.Trim();item.Desc=desc.Text.Trim();item.Option=answer.Text.Trim();
            item.PhotoQuery=photoQuery.Text.Trim();item.Effect=StoryEvents.Effects[Math.Max(0,effect.SelectedIndex)];
            changing=true;
            try{if((string)events.Items[selected]!=Caption(selected))events.Items[selected]=Caption(selected);}
            finally{changing=false;}
        }
        void LoadEvent(int index){
            selected=index;
            var item=draft.Items[index];
            focus.SelectedIndex=item.Focus-1;kind.SelectedIndex=item.World?1:0;
            title.Text=item.Title??"";desc.Text=item.Desc??"";answer.Text=item.Option??"";
            effect.SelectedIndex=Math.Max(0,Array.IndexOf(StoryEvents.Effects,item.Effect));
            count.Text=desc.TextLength+" / 700";
            photoQuery.Text=item.PhotoQuery??"";photo.Show(item.Photo);
        }
        void BuildFlags(Control p){
            var choices=plan.Paths>0?Forge.Layout.Choices(plan.LayoutInfo()):new List<int>{Transitions.Index(plan)};
            paths=List(p,Lang.T("Фокус передачи власти","Focus that transfers power"),
                choices.Select((id,i)=>(i+1)+".  "+plan.Nodes[id].Name).ToArray(),18,14,732);
            paths.Enabled=choices.Count>1;
            identity=Theme.Label(p,"",19,76,730,40,15,false,Theme.Gold);
            flag=new ArtView(p,18,132,348,202,true,tips);
            Theme.Label(p,Lang.T("Исторический флаг","Historical flag"),387,131,364,31,17,true);
            Theme.Label(p,Lang.T("Проверьте страну и год. Для своего флага или символики вымышленного государства выберите собственное изображение.",
                "Check the country and year. For a custom flag or fictional state, use your own image."),387,163,364,68,14,false,Theme.Soft);
            flagQuery=Field(p,Lang.T("Запрос для флага","Flag search"),385,243,365,100);
            var file=Theme.Button(p,Lang.T("Свой файл","Local file"),384,317,178,40);
            var search=Theme.Button(p,Lang.T("Найти флаг","Find flag"),569,317,182,40);
            search.Click+=delegate{PickArt(true,true);};file.Click+=delegate{PickArt(true,false);};
            flag.Remove.Click+=delegate{SetFlag(null);};
            Theme.Line(p,19,400,731);
            Theme.Label(p,Lang.T("Флаг сменится при передаче власти. Если оставить поле изображения пустым, игра выберет флаг по своим правилам.",
                "The flag changes when the new government takes office. Leave the image empty to use the game's flag."),21,411,730,46,14,false,Theme.Soft);
            paths.SelectedIndexChanged+=delegate{StoreFlag();LoadFlag(paths.SelectedIndex);};
            LoadFlag(0);
        }
        void StoreFlag(){
            if(route<0)return;
            PathFlag entry;
            string query=flagQuery.Text.Trim();
            if(!flags.TryGetValue(route+1,out entry))entry=new PathFlag{Path=route+1};
            entry.Query=query;
            if(query==""&&(entry.Art==null||!entry.Art.HasImage))flags.Remove(route+1);
            else flags[route+1]=entry;
        }
        void SetFlag(MediaArt art){
            flags[route+1]=new PathFlag{Path=route+1,Query=flagQuery.Text.Trim(),Art=art};
            StoreFlag();flag.Show(art);UpdateStatus();
        }
        void LoadFlag(int index){
            if(index<0)return;
            route=index;
            var regime=index==0?plan.Regime:plan.Alternatives[index-1].Regime;
            var name=index==0?plan.NewName:plan.Alternatives[index-1].NewName;
            identity.Text=Plan.Regimes[regime]+"   ·   "+(String.IsNullOrWhiteSpace(name)?Lang.Country(plan.Tag):name);
            if(plan.LeaderAt(index)!=null)identity.Text+="   ·   "+plan.LeaderName(index);
            tips.SetToolTip(identity,identity.Text);
            PathFlag entry;
            flags.TryGetValue(route+1,out entry);
            flagQuery.Text=entry==null?"":entry.Query??"";flag.Show(entry==null?null:entry.Art);
        }
        void PickArt(bool isFlag,bool online){
            try{
                string query=(isFlag?flagQuery:photoQuery).Text.Trim();
                var image=MediaPicker.Choose(this,isFlag,query,online,!isFlag&&kind.SelectedIndex==1);
                if(image==null||!image.HasImage)return;
                if(isFlag)SetFlag(image);
                else{draft.Items[selected].Photo=image;photo.Show(image);}
            }catch(Exception ex){
                MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        void Save(){
            try{
                if(plan!=null){
                    StoreEvent();StoreFlag();
                    draft.Disabled=draft.Items.Count>0&&!enabled.Checked;
                    var result=new Plan{Tag=plan.Tag,Language=plan.Language,Paths=plan.Paths,Nodes=plan.Nodes,Events=draft,
                        Flags=flags.Values.OrderBy(f=>f.Path).ToList()};
                    for(int i=0;i<draft.Items.Count;i++){
                        var ev=draft.Items[i];
                        if(string.IsNullOrWhiteSpace(ev.Title)||string.IsNullOrWhiteSpace(ev.Desc)||string.IsNullOrWhiteSpace(ev.Option)||
                            draft.Items.Take(i).Count(x=>x.World==ev.World)>=4){
                            SelectPage(1);events.SelectedIndex=i;
                            throw new InvalidDataException(Lang.T("Заполните заголовок, текст и ответ. Допускается до четырёх событий каждого типа.",
                                "Fill in the headline, text and response. Each event type allows up to four entries."));
                        }
                    }
                    try{StoryEvents.Validate(result);}catch(InvalidDataException){SelectPage(1);throw;}
                    try{PathFlags.Validate(result);}catch(InvalidDataException){SelectPage(2);throw;}
                    var json=Plan.Json();
                    ProjectChanged=json.Serialize(plan.Events)!=json.Serialize(result.Events)||json.Serialize(plan.Flags)!=json.Serialize(result.Flags);
                    if(ProjectChanged){plan.Events=result.Events;plan.Flags=result.Flags;}
                }
                options.Domestic=domestic.Checked;options.World=world.Checked;options.Flags=suggestFlags.Checked;
                options.WebImages=webImages.Enabled&&webImages.Checked;
                DialogResult=DialogResult.OK;
            }catch(Exception ex){
                MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }

        sealed class ArtView:IDisposable {
            readonly PictureBox image;
            readonly Label missing,credit;
            readonly ToolTip tips;
            readonly bool flag;
            internal readonly Button Remove;
            internal ArtView(Control p,int x,int y,int width,int height,bool isFlag,ToolTip help){
                tips=help;flag=isFlag;
                string caption=flag?Lang.T("Флаг пути","Path flag"):Lang.T("Иллюстрация","Picture");
                Theme.Label(p,caption,x+1,y,width-110,26,15,true);
                Remove=Theme.Button(p,Lang.T("Убрать","Remove"),x+width-104,y-2,105,30);
                var frame=new MetalPanel("field");frame.SetBounds(x,y+30,width,height);p.Controls.Add(frame);
                image=new PictureBox{AccessibleName=caption,TabStop=false,BackColor=Theme.Block,SizeMode=PictureBoxSizeMode.Zoom};
                image.SetBounds(6,6,width-12,height-12);frame.Controls.Add(image);
                missing=Theme.Label(frame,flag?Lang.T("Флаг игры","Game flag"):Lang.T("Без своего фото","No custom photo"),
                    7,7,width-14,height-14,15,false,Theme.Sub);
                missing.TextAlign=ContentAlignment.MiddleCenter;missing.BringToFront();
                credit=Theme.Label(p,"",x+1,y+height+29,width-2,19,12,false,Theme.Sub);
            }
            internal void Show(MediaArt art){
                var old=image.Image;
                image.Image=art!=null&&art.HasImage?art.Preview(flag):null;
                if(old!=null)old.Dispose();
                image.Visible=Remove.Enabled=image.Image!=null;missing.Visible=image.Image==null;
                bool remote=image.Image!=null&&!String.IsNullOrWhiteSpace(art.Source);
                credit.Text=image.Image==null?"":remote?"Wikimedia Commons   /   "+art.License:Lang.T("Свой файл","Local file");
                string details=remote?String.Join(Environment.NewLine,new[]{art.Title,art.Artist,art.License,art.Source}
                    .Where(s=>!String.IsNullOrWhiteSpace(s))):credit.Text;
                tips.SetToolTip(credit,details);tips.SetToolTip(image,details);
            }
            public void Dispose(){if(image.Image!=null){var prior=image.Image;image.Image=null;prior.Dispose();}}
        }
        protected override void Dispose(bool disposing){
            if(disposing&&!IsDisposed){if(photo!=null)photo.Dispose();if(flag!=null)flag.Dispose();tips.Dispose();}
            base.Dispose(disposing);
        }
    }
}
