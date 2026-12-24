using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
namespace Forge{
    public class Inspect{
        static string root=AppDomain.CurrentDomain.BaseDirectory;
        static T Get<T>(ForgeWindow form,string field){return (T)typeof(ForgeWindow).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);}
        static void IconFile(){
            using(var s=new FileStream(Path.Combine(root,"logo.ico"),FileMode.Create))
            using(var bw=new BinaryWriter(s)){
                bw.Write((short)0);bw.Write((short)1);bw.Write((short)5);
                long offset=6+16*5, index=6;
                foreach(int size in new[]{16,32,48,128,256}){
                    using(var im=new Bitmap(size,size))
                    using(var g=Graphics.FromImage(im))
                    using(var ms=new MemoryStream()){
                        g.Clear(Theme.Bg);Theme.Logo(g,size*0.04f,size*0.04f,size*0.92f);im.Save(ms,ImageFormat.Png);
                        byte[] b=ms.ToArray();s.Position=index;bw.Write((byte)size);bw.Write((byte)size);bw.Write((ushort)0);bw.Write((short)1);bw.Write((short)32);bw.Write(b.Length);bw.Write((int)offset);index+=16;
                        s.Position=offset;bw.Write(b);offset+=b.Length;
                    }
                }
            }
        }
        static void Snap(Form f,string name){
            f.CreateControl();
            f.PerformLayout();Application.DoEvents();
            using(var im=new Bitmap(f.Width,f.Height)){
                f.DrawToBitmap(im,new Rectangle(0,0,f.Width,f.Height));
                // DrawToBitmap paints native non-client scrollbars last, irrespective of z-order.
                // Render the visible topmost child above each scrollbar as on the desktop.
                foreach(var c in f.Controls.Cast<Control>().Concat(f.Controls.Cast<Control>().SelectMany(parent=>parent.Controls.Cast<Control>())).OfType<ScrollTrim>()){
                    if(!c.Visible||c.Width<2||c.Height<2)continue;
                    if(c.Parent.Controls.GetChildIndex(c)>1)throw new Exception("Scrollbar z-order");
                    Point pt=c.PointToScreen(Point.Empty);
                    c.DrawToBitmap(im,new Rectangle(pt.X-f.Left,pt.Y-f.Top,c.Width,c.Height));
                }
                im.Save(Path.Combine(root,name+".png"));
            }
        }
        static void Invisible(Form f){
            f.ShowInTaskbar=false; f.Opacity=0;f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-5000,-5000);f.Show();Application.DoEvents();
        }
        static void Set(ForgeWindow f,Plan p,bool changed=false){
            var method=typeof(ForgeWindow).GetMethod("SetPlan",BindingFlags.NonPublic|BindingFlags.Instance);
            method.Invoke(f,new object[]{p,Lang.T("ПРОЕКТ","PROJECT"),changed});
        }
        // Fixtures exist only in the UI test binary.
        static void LoadFixture(ForgeWindow f){
            int paths=Get<ComboBox>(f,"mode").SelectedIndex==1?0:Int32.Parse(Get<TextBox>(f,"paths").Text);
            bool leader=Get<Writer>(f,"writer").LeaderOn;
            var p=paths==0?Demo.Soviet():paths==4?ExampleGraph.Four(leader):ExampleGraph.Soviet();
            if(paths>0&&leader&&p.Chief==null)ExampleGraph.AddLeader(p);
            if(paths==0&&leader)p.Chief=ExampleGraph.Four(true).Chief;
            IconPicker.Assign(p);
            Set(f,p);
        }
        static Plan LargerTree(){
            var p=ExampleGraph.Four(false);
            p.Seed=63;p.Shape=1;p.Flexible=true;p.Language=Lang.Code;
            if(Lang.En){
                p.Title="Who will govern from Smolny?";p.Party="Workers' Assembly";p.NewName="Federation of Free Communes";
                string[] parties={"Labour coalition","Factory councils","Provisional cabinet"};
                for(int n=0;n<3;n++){p.Alternatives[n].Party=parties[n];p.Alternatives[n].NewName="";}
            }
            p.Nodes.Clear();
            for(int i=0;i<96;i++)p.Nodes.Add(new Focus{Days=(i%2==0?49:70),Reward="mandate"});
            var graph=p.LayoutInfo();
            string[] industry=Lang.T(
                "Уральские магистрали|Кузнецкий уголь|Волжские верфи|Второй путь|Шахтёрские артели|Цеха в Перми|Линии электропередач|Восточная сталь|Станки для заводов|Двигатели из Уфы|Заказы на броню|Уголь для домен|Медные рудники|Заводские школы|Уральский комбинат|Турбины для Волги|Сибирская дорога|Расширить литейные|Станции снабжения",
                "Rails to the Urals|Kuznetsk coal|Volga foundries|Double the tracks|Miners' cooperatives|Workshops in Perm|Power lines|Steel from the east|Precision lathes|Engines from Ufa|Armor contracts|Fuel the furnaces|Copper mines|Factory schools|The Ural works|Volga turbines|Siberian rail line|Expand the foundries|Supply stations").Split('|');
            string[] army=Lang.T(
                "Полевые штабы|Радиосвязь|Артиллерийские школы|Резерв стрелков|Уроки манёвров|Сибирские округа|Кадры резерва|Новая винтовка|Тактика прорыва|Танковые бригады|Военные учения|Снабжение фронта|Сапёрные полки|Связь с округами|Мобильный резерв|Тяжёлые орудия",
                "Field headquarters|Radio networks|Artillery schools|Rifle reserves|Lessons of the drills|Siberian districts|Reserve officers|A new rifle|Breakthrough tactics|Tank brigades|Field exercises|Supply the front|Engineer regiments|District command|Mobile reserve|Heavy guns").Split('|');
            int[] used=new int[6];
            for(int i=0;i<graph.Count;i++){
                var node=p.Nodes[i];int group=graph[i].Group;int rank=used[group]++;
                node.Name=group==2&&rank<industry.Length?industry[rank]:group==3&&rank<army.Length?army[rank]:ColumnOrder.Names[group]+" "+(rank+1);
                node.Desc=Lang.T("Рабочие Урала предлагают проложить вторую колею через перевалы. Теперь поезда с рудой и оборудованием смогут идти навстречу друг другу.",
                    "Workers in the Urals propose a second track through the mountain passes. Ore trains and eastbound machinery shipments could travel at the same time.");
                if(group==2)node.Reward=new[]{"infrastructure","civilian","logistics","infrastructure","civilian"}[rank%5];
                if(group==3)node.Reward="logistics";
            }
            string[] headings=Lang.T("Вольные коммуны|Конституционное собрание|Заводские советы|Временная директория","Free communes|Constituent assembly|Factory councils|Provisional directorate").Split('|');
            var choices=Layout.Choices(graph);
            for(int i=0;i<choices.Count;i++)p.Nodes[choices[i]].Name=headings[i];
            IconPicker.Assign(p);p.Check();return p;
        }
        static void MapColorTests(Plan p){
            using(var d=new MapColorDialog(p)){
                Invisible(d);
                var hex=d.Controls.OfType<MetalPanel>().SelectMany(c=>c.Controls.OfType<TextBox>()).Single();
                var apply=d.Controls.OfType<Button>().Single(b=>b.Text=="Применить");
                var combo=d.Controls.OfType<ComboBox>().Single();
                hex.Text="#FA";
                if(apply.Enabled)throw new Exception("Invalid hex accepted");
                hex.Text="#427C6D";combo.SelectedIndex=1;hex.Text="935C50";
                combo.SelectedIndex=0;
                if(hex.Text!="#427C6D")throw new Exception("Map color draft lost");
                Snap(d,"map-color");
                apply.PerformClick();
            }
            if(p.MapColor(0)!="#427C6D"||p.MapColor(1)!="#935C50")throw new Exception("Map colors not saved separately");
            using(var d=new MapColorDialog(p)){
                Invisible(d);d.Controls.OfType<Button>().Single(b=>b.Text=="Исходный").PerformClick();
                d.Controls.OfType<Button>().Single(b=>b.Text=="Отмена").PerformClick();
                if(p.MapColor(0)!="#427C6D")throw new Exception("Cancelled map color changed");
            }
        }
        static void EventView(ForgeWindow form,Plan p){
            var o=Get<EventOptions>(form,"stories");o.Domestic=true;o.World=true;o.Flags=true;
            int first=p.LayoutInfo().FindIndex(s=>s.Group==2);
            p.Events.Items.Add(new StoryEvent{Focus=first+1,Title=Lang.T("Первый эшелон через перевал","First train across the pass"),
                Desc=Lang.T("На рассвете бригада путейцев открыла второй путь. Пока первый эшелон с рудой спускается в долину, навстречу ему уже идёт состав с оборудованием для нового цеха.","Railway crews opened the second track at dawn. The ore train is descending into the valley as a shipment of machine tools heads up the pass."),
                Option=Lang.T("Открыть регулярное движение","Begin scheduled services"),Effect="power",PhotoQuery="Ural railway 1936"});
            p.Events.Items.Add(new StoryEvent{World=true,Focus=2,Title=Lang.T("Перемены в столице","A new cabinet"),
                Desc=Lang.T("Иностранные послы ожидают разъяснений.","Foreign ambassadors await a statement."),Option=Lang.T("Пригласить послов","Invite the ambassadors"),Effect="none"});
            p.Flags.Add(new PathFlag{Path=1,Query="Soviet Union"});
            p.Check();
            using(var d=new EventDialog(p,o)){
                Invisible(d);
                for(int i=0;i<3;i++){d.SelectPage(i);Snap(d,new[]{"event-setup","events","flags"}[i]+(Lang.En?"-en":"-ru"));}
            }
        }
        static void CardView(ForgeWindow form,Plan p){
            if(!Get<Button>(form,"card").Visible)throw new Exception("Country card button missing");
            var auto=Bookmarks.Auto(p);
            using(var d=new BookmarkDialog(p)){
                Invisible(d);
                var slots=d.Controls.OfType<ComboBox>().OrderBy(c=>c.Top).ToArray();
                var apply=d.Controls.OfType<Button>().Single(b=>b.Text==Lang.T("Применить","Apply"));
                if(slots.Length!=3||!apply.Enabled)throw new Exception("Invalid initial card selection");
                slots[1].SelectedIndex=slots[0].SelectedIndex;
                if(apply.Enabled)throw new Exception("Duplicate selection accepted");
                slots[0].SelectedIndex=auto[1]-1;
                if(!apply.Enabled)throw new Exception("Changed selection rejected");
                Snap(d,Lang.En?"country-en":"country-ru");
                apply.PerformClick();
                if(!d.ProjectChanged||p.PreviewIds.Count!=3||p.PreviewIds[0]!=auto[1])throw new Exception("Card settings not saved");
            }
            using(var d=new BookmarkDialog(p)){
                Invisible(d);d.Controls.OfType<CheckBox>().Single().Checked=false;
                d.Controls.OfType<Button>().Single(b=>b.Text==Lang.T("Отмена","Cancel")).PerformClick();
                if(p.PreviewDisabled||p.PreviewIds.Count!=3)throw new Exception("Cancel changed selection");
            }
            using(var d=new BookmarkDialog(p)){
                Invisible(d);d.Controls.OfType<Button>().Single(b=>b.Text==Lang.T("Автоподбор","Auto-select")).PerformClick();
                d.Controls.OfType<Button>().Single(b=>b.Text==Lang.T("Применить","Apply")).PerformClick();
                if(p.PreviewIds.Count!=0)throw new Exception("Selection reset failed");
            }
        }
        static void LanguageTests(){
            Lang.Test(false);
            using(var russian=new ForgeWindow(false)){
                Invisible(russian);
                Get<ComboBox>(russian,"provider").SelectedIndex=2;
                Get<TextBox>(russian,"model").Text="google/gemini-3.7-flash";
                Get<TextBox>(russian,"count").Text="96";
                Get<TextBox>(russian,"paths").Text="4";
                Get<TextBox>(russian,"prompt").Text="Четыре пути после забастовки в Ленинграде. Развить промышленность Урала.";
                Get<TextBox>(russian,"limit").Text="0.74";
                var options=Get<MechanicOptions>(russian,"mechanics");options.Create=true;
                var bill=Get<Billing>(russian,"bill");
                var writer=Get<Writer>(russian,"writer");writer.LeaderOn=true;
                var p=LargerTree();MapColorTests(p);EventView(russian,p);
                Set(russian,p,true);Snap(russian,"large-ru");CardView(russian,p);
                using(var d=new PortraitSearchDialog("Анна Северова")){Invisible(d);Snap(d,"portrait-ru");}
                Get<TextBox>(russian,"key").Text="ui-only-fake";
                ForgeWindow english=null;
                russian.ReplaceWindow=next=>{english=next;Invisible(next);};
                Get<Button>(russian,"language").PerformClick();
                if(english==null||!Lang.En)throw new Exception("English switch failed");
                using(english){
                    if(!Object.ReferenceEquals(Get<Plan>(english,"plan"),p)||p.English||!Get<bool>(english,"dirty")||
                       !Object.ReferenceEquals(Get<Billing>(english,"bill"),bill)||bill.Limit!=0.74m||
                       Get<Writer>(english,"writer")!=writer||!writer.LeaderOn||Get<MechanicOptions>(english,"mechanics")!=options||
                       Get<ComboBox>(english,"provider").SelectedIndex!=2||Get<TextBox>(english,"key").Text!="ui-only-fake"||
                       Get<TextBox>(english,"model").Text!="google/gemini-3.7-flash"||Get<TextBox>(english,"count").Text!="96"||
                       Get<TextBox>(english,"paths").Text!="4"||!Get<TextBox>(english,"prompt").Text.StartsWith("Четыре"))
                        throw new Exception("Session state lost across language switch");
                    Get<TextBox>(english,"key").Clear();
                    CountrySearchTests.Run(Get<CountrySearch>(english,"country"));
                    Get<TextBox>(english,"prompt").Text="4 paths after a strike in Leningrad. Expand industry in the Urals.";
                    var en=LargerTree();EventView(english,en);Set(english,en);Get<Board>(english,"board").Focus();
                    if(Get<Label>(english,"reward").Text.Any(c=>c>='А'&&c<='я'))throw new Exception("Untranslated reward");
                    Snap(english,"large-en");CardView(english,en);
                    using(var d=new PortraitSearchDialog("Anna North")){Invisible(d);Snap(d,"portrait-en");}
                    using(var d=new OptionsDialog(2,true,true,true)){Invisible(d);Snap(d,"options-en");}
                    using(var d=new CommandDialog("SOV")){Invisible(d);Snap(d,"commands-en");}
                    using(var d=new NodeDialog(en,Get<Board>(english,"board").Selected)){Invisible(d);Snap(d,"edit-en");}
                    using(var d=new PriceDialog(bill,2,"google/gemini-3.7-flash")){Invisible(d);Snap(d,"rates-en");}
                    ForgeWindow back=null;
                    english.ReplaceWindow=next=>{back=next;Invisible(next);};
                    Get<Button>(english,"language").PerformClick();
                    if(back==null||Lang.En||!en.English||Get<Billing>(back,"bill")!=bill)throw new Exception("Russian switch failed");
                    back.Close();back.Dispose();
                }
            }
            Console.WriteLine("Language switch, account state, unsaved project, map color and new layouts OK");
        }
        static void ConflictDialogs(){
            var p=ExampleGraph.Soviet();
            using(var d=new CommandDialog("SOV")){
                Invisible(d);Snap(d,"commands");
                d.Controls.OfType<Button>().Single(b=>b.Text=="/war FRA").PerformClick();
                if(d.DialogResult!=DialogResult.OK||d.Command!="/war FRA")throw new Exception("Specific war command");
            }
            using(var d=new CommandDialog("SOV")){
                Invisible(d);
                var leader=d.Controls.OfType<MetalPanel>().SelectMany(c=>c.Controls.OfType<TextBox>()).Single(b=>b.AccessibleName=="Имя лидера и источник");
                leader.Text="2 Анна Волкова";
                d.Controls.OfType<Button>().Single(b=>b.Text=="/leader").PerformClick();
                if(d.Command!="/leader 2 Анна Волкова")throw new Exception("Leader command");
            }
            using(var d=new CommandDialog("FRA")){
                Invisible(d);
                d.Controls.OfType<ComboBox>().Single().SelectedIndex=1;
                d.Controls.OfType<Button>().Single(b=>b.Text=="/civilwar democratic").PerformClick();
                if(d.Command!="/civilwar democratic")throw new Exception("Insurgent command");
            }
            var draft=new Focus{CivilWar="auto",WarTargets=new System.Collections.Generic.List<string>{"FRA"}};
            using(var d=new WarDialog(p,draft)){
                Invisible(d);Snap(d,"war");
                var search=d.Controls.OfType<CountrySearch>().Single();
                search.Controls.OfType<TextBox>().Single().Text="ENG";
                d.Controls.OfType<Button>().Single(b=>b.Text=="Добавить").PerformClick();
                d.Controls.OfType<Button>().Single(b=>b.Text=="Отмена").PerformClick();
                if(draft.WarTargets.Count!=1)throw new Exception("Cancelled war edit changed draft");
            }
            using(var d=new WarDialog(p,draft)){
                Invisible(d);
                d.Controls.OfType<ComboBox>().Single().SelectedIndex=3;
                d.Controls.OfType<CountrySearch>().Single().Controls.OfType<TextBox>().Single().Text="ENG";
                d.Controls.OfType<Button>().Single(b=>b.Text=="Применить").PerformClick();
                if(draft.CivilWar!="democratic"||!draft.WarTargets.SequenceEqual(new[]{"FRA","ENG"}))throw new Exception("Conflict draft edit");
            }
            using(var d=new WarTargetDialog(p)){
                Invisible(d);
                var ok=d.Controls.OfType<Button>().Single(b=>b.Text=="Выбрать");
                if(ok.Enabled)throw new Exception("No implicit target");
                d.Controls.OfType<CountrySearch>().Single().Controls.OfType<TextBox>().Single().Text="FRA";
                ok.PerformClick();
                if(d.Target!="FRA")throw new Exception("Manual target");
            }
            Console.WriteLine("Scenario commands, manual target, conflict editing and cancellation OK");
        }
        [STAThread] public static void Main(){
            try{
                Lang.Test(false);
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);IconFile();
                Console.WriteLine("Country count = "+Countries.All.Count+"; "+Countries.Context("SOV"));
                InfluenceTests.Dialog();
                ConflictDialogs();
                using(var f=new ForgeWindow(false)){
                    Invisible(f);
                    CountrySearchTests.Run(Get<CountrySearch>(f,"country"));
                    Snap(f,"empty");
                    using(var d=new MechanicsDialog(null,new MechanicOptions{Create=true,Chain=true,Hide=true,Tag="GER",Allowed=new System.Collections.Generic.List<string>{"GER_mefo_bills_category","GER_cancel_mefos"}},"GER")){Invisible(d);Snap(d,"mechanics");}
                    var buttons=f.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<Button>()).ToList();
                    var go=buttons.First(x=>x.Text.StartsWith("Сгенерировать"));
                    var install=buttons.First(x=>x.Text.StartsWith("Установить"));
                    if(install.Enabled)throw new Exception("Unexpected initial install state");
                    go.PerformClick();
                    if(buttons.Any(x=>x.Text.StartsWith("Пример")))throw new Exception("Example button still present");
                    LoadFixture(f);
                    if(!install.Enabled)throw new Exception("Example did not open");
                    var board=Get<Board>(f,"board");
                    var mode=Get<ComboBox>(f,"mode");
                    var costs=Get<Billing>(f,"bill");
                    var counter=Get<TextBox>(f,"count");
                    var paths=Get<TextBox>(f,"paths");
                    var service=Get<ComboBox>(f,"provider");
                    var writer=Get<Writer>(f,"writer");
                    var lim=Get<TextBox>(f,"limit");
                    var panel=(Panel)board.Parent;
                    if(board.Plan.Paths!=2||board.Graph==null||board.Graph.Count!=36)throw new Exception("Separate sample");
                    Get<TextBox>(f,"prompt").Text="Anarchy path. От стачки в Ленинграде к союзу вольных коммун.";
                    Get<TextBox>(f,"key").Text="synthetic";
                    lim.Text="0,001";
                    if(costs.Limit!=0.001m||Get<BillQuote>(f,"current").Fits)throw new Exception("Session cap");
                    go.PerformClick();
                    if(costs.Spent!=0||costs.Reserved!=0||costs.Last!=null)throw new Exception("Budget should prevent any dispatch");
                    Get<TextBox>(f,"key").Clear();
                    lim.Text="0.50";
                    if(!Get<BillQuote>(f,"current").Fits)throw new Exception("Reset cap");
                    LoadFixture(f);Snap(f,"preview");
                    var jumpButtons=Get<Button[]>(f,"jumps");
                    if(!jumpButtons.OrderBy(j=>j.Left).Select(j=>Array.IndexOf(jumpButtons,j)).SequenceEqual(new[]{2,3,4,5,0,1}))throw new Exception("Column order in shortcuts");
                    if(board.Graph[board.Selected].Group!=2||panel.AutoScrollPosition.X!=0)throw new Exception("Not starting at industry");
                    Size oldSize=f.ClientSize;
                    f.ClientSize=new Size(1100,650);
                    var headerButtons=new[]{"card","mapColor","politics","brief"}.Select(key=>Get<Button>(f,key)).ToArray();
                    for(int i=0;i<headerButtons.Length;i++){
                        var c=headerButtons[i];
                        if(c.TabIndex!=i||c.Left<0||c.Right>c.Parent.Width||i>0&&headerButtons[i-1].Right>c.Left&&c.Visible)throw new Exception("Card header controls overlap");
                    }
                    foreach(var j in jumpButtons)if(!j.Visible||j.Left<0||j.Right>j.Parent.Width||j.TabIndex!=headerButtons.Length+ColumnOrder.Slot(Array.IndexOf(jumpButtons,j)))throw new Exception("Narrow shortcut");
                    Snap(f,"narrow-branches");
                    f.ClientSize=oldSize;
                    buttons.Single(b=>b.Text=="Армия").PerformClick();Application.DoEvents();
                    if(panel.AutoScrollPosition.X>=0||board.Graph[board.Selected].Group!=3)throw new Exception("Group jump");
                    Snap(f,"army");
                    using(var d=new RouteDialog(board.Plan)){Invisible(d);Snap(d,"routes");d.Controls.OfType<Button>().Single(b=>b.Text=="Применить").PerformClick();}
                    Get<TextBox>(f,"prompt").Text="Четыре политических пути. Дай каждому свои идеи и сторонников.";
                    if(paths.Text!="4")throw new Exception("Path count from prompt");
                    counter.Text="5";lim.Text="0.9";
                    if(Get<BillQuote>(f,"current")!=null)throw new Exception("Too many paths");
                    paths.Text="2";lim.Text="1";
                    if(!Get<BillQuote>(f,"current").Fits)throw new Exception("Small tree");
                    paths.Text="4";counter.Text="61";lim.Text="2";
                    if(Get<BillQuote>(f,"current").Output<4800)throw new Exception("Large tree");
                    var set=typeof(ForgeWindow).GetMethod("SetPlan",BindingFlags.NonPublic|BindingFlags.Instance);
                    var sample=ExampleGraph.Soviet();
                    sample.Paths=3;sample.Alternatives.Add(new Outcome{Regime="communism",NewName="СССР",Party="Советы"});
                    set.Invoke(f,new object[]{sample,"ПРОВЕРКА",false});
                    if(board.Graph==null||Layout.Choices(board.Graph).Count!=3)throw new Exception("Three paths not loaded");
                    using(var d=new RouteDialog(sample)){Invisible(d);d.Controls.OfType<Button>().Single(b=>b.Text=="Применить").PerformClick();}
                    service.SelectedIndex=2;
                    if(Get<TextBox>(f,"model").Text!="google/gemini-3.7-flash"||Get<BillQuote>(f,"current")==null)throw new Exception("OpenRouter defaults");
                    writer.LeaderOn=writer.WebOn=writer.PortraitOn=true;
                    typeof(ForgeWindow).GetMethod("UpdateOptions",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(f,null);
                    counter.Text="42";lim.Text="0.50";
                    LoadFixture(f);sample=board.Plan;
                    if(board.Graph==null||Layout.Choices(board.Graph).Count!=4||!Get<Button>(f,"brief").Visible||sample.Nodes.Count!=42)throw new Exception("Four paths and leader");
                    Get<TextBox>(f,"prompt").Select(0,0);board.Focus();Snap(f,"custom");
                    if(!Get<Button>(f,"politics").Visible||!Get<Button>(f,"decisions").Visible)throw new Exception("New settings hidden");
                    using(var d=new PoliticsDialog(sample,0)){Invisible(d);Snap(d,"politics");}
                    Mechanics.Demo(sample,true);
                    using(var d=new MechanicsDialog(sample,new MechanicOptions(),sample.Tag)){Invisible(d);Snap(d,"mechanics-project");}
                    using(var d=new InfluenceDialog(sample,new System.Collections.Generic.List<Influence>{new Influence{Target="ENG",Ideology="auto",Points=10},new Influence{Target="FRA",Ideology="auto",Points=10}})){Invisible(d);Snap(d,"influence");}
                    foreach(int part in new[]{3,4,5,0,1,2}){
                        jumpButtons[part].PerformClick();Application.DoEvents();
                        if(board.Graph[board.Selected].Group!=part||(part==2)!=(panel.AutoScrollPosition.X==0))throw new Exception("Flexible group jump "+part);
                    }
                    var keyDown=typeof(Board).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic);
                    foreach(int part in new[]{3,4,5,0,1}){
                        int prior=board.Graph[board.Selected].Group;
                        for(int step=0;step<board.Graph.Count&&board.Graph[board.Selected].Group==prior;step++)
                            keyDown.Invoke(board,new object[]{new KeyEventArgs(Keys.Right)});
                        if(board.Graph[board.Selected].Group!=part)throw new Exception("Arrow navigation "+part);
                    }
                    keyDown.Invoke(board,new object[]{new KeyEventArgs(Keys.Control|Keys.Home)});
                    if(board.Graph[board.Selected].Group!=2)throw new Exception("Home should navigate to industry");
                    using(var d=new OptionsDialog(2,true,true,true)){Invisible(d);Snap(d,"options");d.Controls.OfType<Button>().Single(b=>b.Text=="Применить").PerformClick();if(!d.LeaderOn||!d.WebOn||!d.PortraitOn)throw new Exception("Options");}
                    using(var d=new BriefDialog(sample)){
                        Invisible(d);Snap(d,"brief");
                        var bio=d.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<TextBox>()).Single(b=>b.AccessibleName=="Биография");
                        bio.Text="Проверка правки биографии.";
                        d.Controls.OfType<Button>().Single(b=>b.Text=="Применить").PerformClick();
                        if(!d.Changed||sample.Chief.Bio!="Проверка правки биографии.")throw new Exception("Biography edit failed");
                    }
                    using(var d=new RouteDialog(sample,board.Graph)){Invisible(d);Snap(d,"four");}
                    Get<TextBox>(f,"key").Text="fake-test";
                    service.SelectedIndex=Ai.Local;
                    lim.Text="0";
                    if(writer.WebOn||writer.PortraitOn||Get<TextBox>(f,"key").Visible||Get<TextBox>(f,"key").Text!=""||!Get<Button>(f,"detect").Visible||!Get<RuleSection>(f,"local").Visible||Get<RuleSection>(f,"budget").Visible)throw new Exception("Local mode visibility");
                    if(!Get<BillQuote>(f,"current").Fits||Get<BillQuote>(f,"current").Cost!=0m||Get<TextBox>(f,"model").Text!="qwen2.5:7b")throw new Exception("Free preview");
                    Snap(f,"ollama");
                    service.SelectedIndex=0;
                    if(!Get<TextBox>(f,"key").Visible||Get<Button>(f,"detect").Visible||!Get<RuleSection>(f,"budget").Visible||Get<BillQuote>(f,"current").Fits)throw new Exception("Reverted to paid");
                    lim.Text="0.5";
                    if(writer.WebOn||writer.PortraitOn)throw new Exception("Options leaked across providers");
                    sample.Paths=2;sample.Alternatives.RemoveRange(1,2);sample.Nodes.RemoveRange(5,sample.Nodes.Count-5);
                    set.Invoke(f,new object[]{sample,"ПРОВЕРКА",false});board.Pick(4);
                    if(board.Graph.Count!=5||Get<Button[]>(f,"jumps")[0].Visible)throw new Exception("Small graph");
                    Snap(f,"five");
                    sample.Paths=0;sample.Alternatives.Clear();sample.Nodes.ForEach(node=>node.Reward="mandate");
                    set.Invoke(f,new object[]{sample,"ПРОВЕРКА",false});board.Pick(4);
                    using(var d=new NodeDialog(sample,4)){Invisible(d);d.Controls.OfType<Button>().Single(b=>b.Text=="Применить").PerformClick();}
                    mode.SelectedIndex=1;counter.Text="24";
                    LoadFixture(f);Application.DoEvents();Snap(f,"classic");
                    if(board.Plan.Paths!=0||board.Graph!=null||panel.HorizontalScroll.Visible)throw new Exception("Switch to classic");
                    f.ClientSize=new Size(1064,665);Snap(f,"small");
                    board.Pick(3); Application.DoEvents();
                    Console.WriteLine("Scrollbars (H,V) = "+panel.HorizontalScroll.Visible+","+panel.VerticalScroll.Visible+"; canvas "+board.Size+" viewport "+panel.ClientSize+" country "+board.Plan.Tag+" #"+board.Selected);
                    panel.AutoScrollPosition=new Point(0,210);Snap(f,"small-end");
                    using(var dlg=new NodeDialog(board.Plan,3)){
                        Invisible(dlg);Snap(dlg,"edit");
                        dlg.Controls.OfType<ComboBox>().Single(x=>x.Items.Count==3).SelectedIndex=2;
                        var icons=dlg.Controls.OfType<ComboBox>().Single(x=>x.Items.Count==IconPicker.Catalog.Count+1);icons.SelectedIndex=1;
                        dlg.Controls.OfType<Button>().First(x=>x.Text=="Применить").PerformClick();Application.DoEvents();
                        if(IconPicker.Catalog[board.Plan.Nodes[3].Icon]!=icons.Text||board.Plan.Nodes[3].Days!=70)throw new Exception("Node edit failed");
                    }
                    using(var prices=new PriceDialog(new Billing(),0,Ai.Models[0])){Invisible(prices);Snap(prices,"rates");}
                    using(var dlg=new PathDialog(board.Plan)){
                        Invisible(dlg);Snap(dlg,"path");
                        dlg.Controls.OfType<ComboBox>().First().SelectedIndex=0;
                        dlg.Controls.OfType<Button>().First(x=>x.Text=="Применить").PerformClick();Application.DoEvents();
                        if(board.Plan.Regime!="keep")throw new Exception("Regime edit failed");
                    }
                    Console.WriteLine("Checked blank form, sample, editing focus days and political transition");
                    f.Close();
                }
                LanguageTests();
                Console.WriteLine("OK");
            }catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
        }
    }
}
