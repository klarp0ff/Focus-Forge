using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Net;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;

[assembly:AssemblyTitle("Focus Forge")]
[assembly:AssemblyProduct("Focus Forge")]
[assembly:AssemblyDescription("Редактор национальных фокусов для Hearts of Iron IV")]
[assembly:AssemblyVersion("0.5.2.0")]
namespace Forge {
    internal class ForgeForm:Form{
        static readonly Icon AppIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        protected ForgeForm(){Icon=AppIcon;}
    }
    internal class ForgeWindow:ForgeForm{
        readonly MetalPanel side=new MetalPanel(),head=new MetalPanel(),info=new MetalPanel();
        readonly Panel viewport=new TreeViewport(),sections=new Panel();
        readonly Board board=new Board();
        readonly Label title,subtitle,badge,status,focusName,focusDesc,reward,extra;
        readonly Label estimate,reserve,last,total,available,focusCount;
        readonly CountrySearch country;
        readonly ComboBox provider,mode;
        readonly MechanicOptions mechanics=new MechanicOptions();
        readonly Button decisions,politics,commands,eventButton;
        readonly EventOptions stories=new EventOptions();
        readonly Button[] jumps=new Button[6];
        readonly ScrollTrim leftRail,xRail,yRail;
        int seed=new Random().Next(10000);
        readonly TextBox count,paths;
        readonly Button options,brief;
        readonly Writer writer=new Writer();
        int lastHint=-1;
        string issue;
        decimal? runCost;
        bool runUncertain;
        int Amount{get{int n;return int.TryParse(count.Text,out n)?n:0;}}
        int Paths{get{int n;if(mode.SelectedIndex==1)return 0;return int.TryParse(paths.Text,out n)&&n>=1?(n==1?0:n):-1;}}
        readonly RuleSection scenario,service,budget,local;
        readonly Label keyLabel,localCalls,localCost;
        readonly Button detect;
        bool IsLocal{get{return provider.SelectedIndex==Ai.Local;}}
        readonly TextBox prompt,key,model,limit;
        readonly Button generate,language,card,mapColor,save,open,install,edit,settings,restore,prices;
        readonly string[] tags;
        readonly Billing bill=new Billing();
        readonly ToolTip tips=new ToolTip{AutoPopDelay=20000,InitialDelay=300,ReshowDelay=150};
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=220};
        Plan plan;BillQuote current;
        CancellationTokenSource pending;
        bool dirty,limitValid;
        const int L=458;
        public ForgeWindow(bool loadActive=true,ForgeWindow previous=null){
            Text=Lang.T("Focus Forge 0.5.2   ·   Редактор национальных фокусов","Focus Forge 0.5.2   ·   National Focus Editor");BackColor=Theme.Bg;Font=Theme.F(14);ForeColor=Theme.Ink;
            AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
            MinimumSize=new Size(1140,700);StartPosition=FormStartPosition.CenterScreen;
            var work=Screen.PrimaryScreen.WorkingArea;
            ClientSize=new Size(Math.Min(1420,work.Width-45),Math.Min(896,work.Height-60));
            Controls.AddRange(new Control[]{side,head,viewport,info});
            viewport.AutoScroll=true;viewport.Controls.Add(board);
            board.Pick=Pick;board.Edit=EditNode;
            Theme.Label(side,Lang.T("Параметры генерации","Generation settings"),12,10,L-125,39,22,true).TextAlign=ContentAlignment.MiddleCenter;
            language=Theme.Button(side,Lang.T("English","Русский"),L-114,12,99,34);
            tips.SetToolTip(language,Lang.T("Switch to English","Переключить на русский язык"));
            language.Click+=delegate{SwitchLanguage();};
            sections.BackColor=Theme.Panel;sections.AutoScroll=true;side.Controls.Add(sections);
            int sw=L-40;
            scenario=new RuleSection(sections,Lang.T("Сценарий","Scenario"),sw,300);
            service=new RuleSection(sections,Lang.T("Подключение к ИИ","AI connection"),sw,156);
            budget=new RuleSection(sections,Lang.T("Расходы за сеанс","Session costs"),sw,251);
            local=new RuleSection(sections,Lang.T("Локальная генерация","Local generation"),sw,251);local.Visible=false;
            scenario.Changed=service.Changed=budget.Changed=local.Changed=ArrangeSections;
            var priceLine=local.Row(36,Lang.T("Расходы на API","API cost"));priceLine.Width=190;
            localCost=Theme.Label(priceLine.Parent,Lang.T("$0 · без ключа","$0 · no key"),197,0,200,40,15,true,Theme.Mint);localCost.TextAlign=ContentAlignment.MiddleRight;
            var steps=local.Row(76,Lang.T("Запросов к модели","Model requests"));steps.Width=185;
            localCalls=Theme.Label(steps.Parent,"",199,0,198,40,15,true,Theme.Gold);localCalls.TextAlign=ContentAlignment.MiddleRight;
            var note=local.Row(116,Lang.T("Как запустить Ollama","Getting started with Ollama"),"",135);
            note.SetBounds(16,6,365,25);
            Theme.Label(note.Parent,Lang.T("Запустите Ollama и нажмите 'Найти модели'. Если список пуст, скачайте модель в PowerShell.","Start Ollama and click 'Find models'. If the list is empty, download a model in PowerShell."),16,32,388,42,14,false,Theme.Soft);
            var pull=Theme.Input(note.Parent,"ollama pull qwen2.5:7b",10,77,395,32);pull.ReadOnly=true;pull.ForeColor=Theme.Gold;pull.BackColor=Theme.Block;
            Theme.Label(note.Parent,Lang.T("Модель на этом ПК   ·   127.0.0.1:11434","Local model   ·   127.0.0.1:11434"),16,108,385,22,13,false,Theme.Sub);
            tags=Countries.All.Keys.OrderBy(x=>x=="SOV"?"":CountrySearch.LabelFor(x),StringComparer.CurrentCultureIgnoreCase).ToArray();
            var cRow=scenario.Row(76,Lang.T("Страна","Country"),"release_nations");
            country=new CountrySearch(cRow.Parent,tags,157,4,250);
            tips.SetToolTip(country,Lang.T("Введите тег или начало названия. Например, GER или Герм.","Enter a tag or start typing a name, such as GER or Germ."));
            decisions=Theme.Button(scenario,Lang.T("Решения и механики","Decisions"),7,262,199,36);
            eventButton=Theme.Button(scenario,Lang.T("События и флаги","Events and flags"),211,262,200,36);
            eventButton.Click+=delegate{
                if(pending!=null)return;
                using(var dialog=new EventDialog(plan,stories)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    UpdateOptions();RefreshCost();
                    if(plan!=null&&dialog.ProjectChanged)MarkChanged();
                    SetStatus(Lang.T("Настройки сохранены. ","Settings saved. ")+PathFlags.Summary(plan));
                }
            };
            decisions.Click+=delegate{
                if(pending!=null)return;
                using(var dialog=new MechanicsDialog(plan,mechanics,country.SelectedTag)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    UpdateOptions();RefreshCost();
                    if(plan!=null&&dialog.ProjectChanged)MarkChanged();
                    SetStatus(Lang.T("Настройки решений сохранены. Перед установкой проверьте механики в проекте.","Decision settings saved. Review the project mechanics before installing."));
                }
            };
            options=Theme.Button(scenario,Lang.T("Лидер и поиск","Leader and search"),253,2,157,32);
            options.Click+=delegate{
                using(var dialog=new OptionsDialog(provider.SelectedIndex,writer.LeaderOn,writer.WebOn,writer.PortraitOn)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    writer.LeaderOn=dialog.LeaderOn;writer.WebOn=dialog.WebOn;writer.PortraitOn=dialog.PortraitOn;
                    UpdateOptions();RefreshCost();
                }
            };
            mode=Theme.List(scenario.Row(36,Lang.T("Формат","Layout"),"take_over_faction_leadership").Parent,new[]{Lang.T("Свободный","Flexible"),Lang.T("Классический · один путь","Classic · one path")},157,4,250);
            tips.SetToolTip(mode,Lang.T("В свободном формате укажите число политических путей. В классическом один политический путь.","Choose the number of political paths in flexible mode. Classic mode has one political path."));
            focusCount=scenario.Row(116,Lang.T("Фокусы","Focuses"),"wargoals");focusCount.Width=96;
            count=Theme.Input(focusCount.Parent,"36",142,4,107,32);count.MaxLength=10;count.AccessibleName=Lang.T("Количество фокусов","Number of focuses");
            Theme.Label(focusCount.Parent,Lang.T("Путей","Paths"),262,0,66,40,15,true);
            paths=Theme.Input(focusCount.Parent,"2",326,4,81,32);paths.MaxLength=10;paths.AccessibleName=Lang.T("Количество политических путей","Number of political paths");
            tips.SetToolTip(paths,Lang.T("Число взаимоисключающих политических путей. Можно написать '4 пути' в замысле. Для N путей нужно хотя бы N + 2 фокуса.","Number of mutually exclusive political paths. You can type '4 paths' in the prompt. For N paths, allow at least N + 2 focuses."));
            tips.SetToolTip(count,Lang.T("Введите любое целое число от 5. Для шести направлений нужно на 7 фокусов больше, чем путей.","Enter a whole number of at least five. A tree with all six branches needs at least seven more focuses than paths."));
            var promptRow=scenario.Row(156,Lang.T("Замысел сценария","Scenario prompt"),"",104);
            promptRow.SetBounds(14,3,238,24);
            commands=Theme.Button(promptRow.Parent,Lang.T("Команды","Commands"),266,0,141,29);
            tips.SetToolTip(commands,Lang.T("Добавить /leader, /war или /civilwar в замысел сценария.","Add /leader, /war or /civilwar to your prompt."));
            commands.Click+=delegate{
                if(pending!=null)return;
                using(var dialog=new CommandDialog(country.SelectedTag)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    string suffix=(prompt.TextLength>0&&!prompt.Text.EndsWith("\n")?Environment.NewLine:"")+dialog.Command;
                    if(prompt.TextLength+suffix.Length>prompt.MaxLength){
                        SetStatus(Lang.T("В поле замысла не хватает места для команды. Сократите текст.","There is no room for the command. Shorten the prompt first."),true);return;
                    }
                    prompt.AppendText(suffix);prompt.Focus();prompt.SelectionStart=prompt.TextLength;prompt.ScrollToCaret();
                    SetStatus(Lang.T("Команда ","Command ")+dialog.Command+Lang.T(" добавлена. После генерации проверьте эффекты в окне фокуса."," added. Check the focus effects after generation."));
                }
            };
            prompt=Theme.Input(promptRow.Parent,"",8,28,399,71,true);prompt.MaxLength=3000;
            var placeholder=Theme.Label(prompt.Parent,Lang.T("Например, 4 пути. Начни с забастовки в порту и придумай лидера восстания.","For example, 4 paths. Start with a dock strike and invent a leader for the uprising."),10,7,371,51,14,false,Theme.Sub);
            placeholder.TextAlign=ContentAlignment.TopLeft;placeholder.BackColor=Theme.Block;placeholder.BringToFront();
            placeholder.Click+=delegate{prompt.Focus();};
            prompt.GotFocus+=delegate{placeholder.Visible=false;};
            prompt.LostFocus+=delegate{placeholder.Visible=prompt.Text.Length==0;};
            prompt.TextChanged+=delegate{
                placeholder.Visible=!prompt.Focused&&prompt.Text.Length==0;
                int n=System.Text.RegularExpressions.Regex.Matches(prompt.Text,@"(?i)(?<![\w/])/(?:war|civilwar|leader)\b").Count;
                commands.Text=n==0?Lang.T("Команды","Commands"):Lang.T("Команды  ·  ","Commands  ·  ")+n;
                ((GameButton)commands).Primary=n>0;commands.Invalidate();
            };
            tips.SetToolTip(prompt,Lang.T("Опишите путь страны. Системные инструкции редактор добавит сам.","Describe the path you want. The editor adds the system instructions."));
            options.TabIndex=0;mode.Parent.TabIndex=1;country.Parent.TabIndex=2;
            focusCount.Parent.TabIndex=3;promptRow.Parent.TabIndex=4;decisions.TabIndex=5;
            provider=Theme.List(service.Row(36,Lang.T("Сервис","Provider"),"military_access_docking_rights").Parent,Ai.Providers,157,4,250);
            model=Theme.Input(service.Row(76,Lang.T("Модель","Model"),"production_licenses").Parent,Ai.Models[0],157,4,250,32);model.MaxLength=120;
            keyLabel=service.Row(116,Lang.T("API-ключ","API key"),"guarantee_independence");
            detect=Theme.Button(keyLabel.Parent,Lang.T("Найти модели","Find models"),157,3,250,34,true);detect.Visible=false;detect.Click+=FindModels;
            key=Theme.Input(keyLabel.Parent,"",157,4,250,32);key.UseSystemPasswordChar=true;key.MaxLength=500;
            tips.SetToolTip(key,Lang.T("Ключ остаётся в памяти до смены провайдера или закрытия программы.","The key stays in memory until you switch providers or close the editor."));
            provider.SelectedIndexChanged+=delegate{
                key.Clear();
                if(provider.SelectedIndex!=2)writer.WebOn=writer.PortraitOn=false;
                UpdateOptions();
                model.Text=provider.SelectedIndex==2?"google/gemini-3.7-flash":Ai.Models[provider.SelectedIndex];
                keyLabel.Text=IsLocal?"Ollama":Lang.T("API-ключ","API key");key.Parent.Visible=!IsLocal;detect.Visible=IsLocal;
                local.Visible=IsLocal;budget.Visible=!IsLocal;
                tips.SetToolTip(model,IsLocal?Lang.T("Имя модели из списка Ollama, например qwen2.5:7b","An Ollama model name, for example qwen2.5:7b"):model.Text);
                SetStatus(IsLocal?Lang.T("Текст создаётся локально. Поиск изображений включается отдельно.","Text is generated locally. Online image search is optional."):Lang.T("API оплачивается отдельно. Ключ используется только в этом сеансе.","API charges apply. Your key is used only in this session."));
                ArrangeSections();RefreshCost();
            };
            prices=Theme.Button(budget,Lang.T("Тарифы","Pricing"),299,2,111,32);
            prices.Click+=delegate{using(var dialog=new PriceDialog(bill,provider.SelectedIndex,model.Text.Trim())){dialog.ShowDialog(this);RefreshCost();}};
            var rule=budget.Row(36,Lang.T("Лимит на сеанс, $","Session limit, $"),"maximum_fort_level");
            rule.Width=193;
            limit=Theme.Input(rule.Parent,Money.Number(bill.Limit),248,4,159,32);limit.MaxLength=13;
            tips.SetToolTip(limit,Lang.T("Лимит в долларах на текущий запуск. Ноль блокирует платные запросы. Можно использовать точку или запятую.","Session spending limit in USD. Zero blocks paid requests. Use either a decimal point or a comma."));
            estimate=MoneyRow(76,Lang.T("Прогноз стоимости","Estimated cost"));
            reserve=MoneyRow(111,Lang.T("Нужно для отправки","Required reserve"));
            last=MoneyRow(146,Lang.T("Последняя генерация","Last generation"));
            total=MoneyRow(181,Lang.T("Потрачено за сеанс","Session spending"));
            available=MoneyRow(216,Lang.T("Осталось по лимиту","Remaining"));
            timer.Tick+=delegate{timer.Stop();if(!IsDisposed&&pending==null)RefreshCost();};
            prompt.TextChanged+=Requote;model.TextChanged+=Requote;
            country.SelectedIndexChanged+=delegate{
                if(mechanics.Hide&&country.SelectedTag!=null&&country.SelectedTag!=mechanics.Tag){
                    mechanics.Hide=false;UpdateOptions();
                    SetStatus(Lang.T("Для другой страны скрытие отключено. Выбери её решения в настройках.","Hiding was turned off for the new country. Choose its decisions in settings."));
                }
                RefreshCost();
            };
            count.TextChanged+=Requote;paths.TextChanged+=Requote;
            paths.Leave+=delegate{if(mode.SelectedIndex==0&&Paths==0)mode.SelectedIndex=1;};
            prompt.TextChanged+=delegate{
                int hint=Writer.SuggestPaths(prompt.Text);
                if(lastHint==hint)return;
                lastHint=hint;
                if(hint<1)return;
                if(hint==1)mode.SelectedIndex=1;
                else {mode.SelectedIndex=0;paths.Text=hint.ToString();}
            };
            mode.SelectedIndexChanged+=delegate{
                paths.Enabled=mode.SelectedIndex==0;
                if(!paths.Enabled){paths.Tag=paths.Text;paths.Text="1";}
                else if(paths.Text=="1")paths.Text=(paths.Tag as string)=="1"?"2":(paths.Tag as string??"2");
                RefreshCost();
            };
            limit.TextChanged+=delegate{RefreshCost();};
            generate=Theme.Button(side,Lang.T("Сгенерировать дерево","Generate tree"),14,0,L-28,39,true);generate.Click+=Generate;
            status=Theme.Label(side,Lang.T("API оплачивается отдельно. Ключ используется только в этом сеансе.","API charges apply. Your key is used only in this session."),17,0,L-33,43,13,false,Theme.Soft);
            card=Theme.Button(head,Lang.T("Выбор страны","Country card"),0,6,145,28);card.Visible=false;
            tips.SetToolTip(card,Lang.T("Выберите три фокуса для экрана выбора страны в 1936 году.","Select three focuses for the 1936 country selection screen."));
            card.Click+=delegate{
                if(plan==null||pending!=null)return;
                using(var dialog=new BookmarkDialog(plan)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK||!dialog.ProjectChanged)return;
                    MarkChanged();
                    SetStatus(Lang.T("Карточка страны изменена. Установите проект, чтобы применить её в игре.","Country card updated. Install the project to apply it in the game."));
                }
            };
            mapColor=Theme.Button(head,Lang.T("Цвет карты","Map color"),0,6,118,28);mapColor.Visible=false;
            mapColor.Click+=delegate{
                if(plan==null||pending!=null)return;
                int index=plan.Paths>0?Forge.Layout.Choices(board.Graph).IndexOf(board.Selected):0;
                using(var dialog=new MapColorDialog(plan,Math.Max(0,index))){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    MarkChanged();
                    SetStatus(Lang.T("Цвета путей обновлены в проекте. Для игры установите новую версию дерева.","Path colors updated. Install the revised tree to apply them in the game."));
                }
            };
            politics=Theme.Button(head,Lang.T("Лидеры путей","Path leaders"),0,6,154,28);politics.Visible=false;
            politics.Click+=delegate{
                if(plan==null||pending!=null)return;
                int index=plan.Paths>0?Forge.Layout.Choices(board.Graph).IndexOf(board.Selected):0;
                using(var d=new PoliticsDialog(plan,Math.Max(0,index))){
                    if(d.ShowDialog(this)!=DialogResult.OK)return;
                    brief.Visible=plan.Chief!=null||!String.IsNullOrEmpty(plan.Research);
                    MarkChanged();Arrange();
                    SetStatus(Lang.T("Лидеры обновлены. Проверьте имена в названиях и описаниях фокусов.","Leaders updated. Review their names in focus titles and descriptions."));
                }
            };
            brief=Theme.Button(head,Lang.T("Справка","Notes"),0,6,115,28);brief.Visible=false;
            tips.SetToolTip(brief,Lang.T("Справка и биография лидера первого пути","Background and first path leader biography"));
            brief.Click+=delegate{
                if(plan==null||pending!=null)return;
                using(var d=new BriefDialog(plan)){
                    if(d.ShowDialog(this)!=DialogResult.OK||!d.Changed)return;
                    dirty=true;badge.Text=Lang.T("ИЗМЕНЕНО    /    ","EDITED    /    ")+plan.Tag+"    /    "+plan.Nodes.Count+Lang.T(" ФОК."," FOCUSES");
                    Pick(board.Selected);SetStatus(Lang.T("Данные лидера изменены в проекте. Проверьте упоминания имени в фокусах.","Leader details updated. Check how the leader is named in the focus text."));
                }
            };
            badge=Theme.Label(head,Lang.T("НОВОЕ ДЕРЕВО","NEW TREE"),19,9,355,23,13,true,Theme.Gold);
            title=Theme.Label(head,Lang.T("Национальные фокусы","National focuses"),15,26,464,35,22,true);title.TextAlign=ContentAlignment.MiddleCenter;
            subtitle=Theme.Label(head,Lang.T("Промышленность, армия, авиация, флот, внутренняя и внешняя политика","Industry, army, air force, navy, domestic and foreign policy"),17,61,590,23,14,false,Theme.Soft);
            subtitle.TextAlign=ContentAlignment.MiddleCenter;
            save=Theme.Button(info,Lang.T("Сохранить","Save"),0,0,117,36);save.Enabled=false;
            open=Theme.Button(info,Lang.T("Открыть","Open"),0,0,110,36);
            install=Theme.Button(info,Lang.T("Установить…","Install..."),0,0,145,36,true);install.Enabled=false;
            restore=Theme.Button(info,Lang.T("Вернуть оригинальные фокусы…","Restore original focuses..."),0,0,262,36);restore.Click+=delegate{RestoreFocus();};
            save.Click+=delegate{SavePlan();};open.Click+=delegate{OpenPlan();};install.Click+=delegate{ApplyPlan();};
            tips.SetToolTip(save,Lang.T("Сохранить дерево в файл JSON без ключа и промпта.","Save the tree as JSON without the API key or prompt."));
            tips.SetToolTip(open,Lang.T("Открыть сохранённый проект или копию из истории.","Open a saved project or an archived copy."));
            tips.SetToolTip(install,Lang.T("Установить дерево в ","Install the tree in ")+Install.Folder+Lang.T(" после подтверждения."," after confirmation."));
            tips.SetToolTip(restore,Lang.T("Убрать установленное дерево Focus Forge, сохранив его в истории. Открытый проект останется в редакторе.","Move the installed tree to history. The open project will stay in the editor."));
            focusName=Theme.Label(info,Lang.T("Дерево для новой кампании 1936 года","Focus tree for a new 1936 campaign"),17,12,700,29,18,true);
            focusDesc=Theme.Label(info,Lang.T("Здесь появятся описание и награда выбранного фокуса. Проект можно открыть, изменить и сохранить до установки.","Select a focus to see its description and reward. You can open, edit and save the project before installing it."),17,45,785,55,14,false,Theme.Soft);
            focusDesc.TextAlign=ContentAlignment.TopLeft;
            reward=Theme.Label(info,Lang.T("Установка заменяет дерево только у выбранной страны.","Installation replaces the tree for the selected country only."),17,101,790,23,14,true,Theme.Mint);
            extra=Theme.Label(info,Install.Folder,17,125,850,23,13,false,Theme.Gold);
            edit=Theme.Button(info,Lang.T("Изменить","Edit"),0,11,122,34);edit.Click+=delegate{EditNode();};edit.Visible=false;
            settings=Theme.Button(info,Lang.T("Параметры пути","Path settings"),0,103,158,34);settings.Visible=false;settings.Click+=delegate{EditPath();};
            leftRail=new ScrollTrim(sections,true);
            xRail=new ScrollTrim(viewport,false);yRail=new ScrollTrim(viewport,true);
            string[] shortcuts=ColumnOrder.Names;
            for(int j=0;j<6;j++){
                int group=j;
                jumps[j]=Theme.Button(head,shortcuts[j],0,81,120,33);
                jumps[j].Visible=false;jumps[j].Click+=delegate{board.MoveToGroup(group);};
            }
            Resize+=delegate{Arrange();};
            FormClosing+=delegate(object s,FormClosingEventArgs a){if(switching)return;if(!Discard())a.Cancel=true;else if(pending!=null)pending.Cancel();};
            FormClosed+=delegate{timer.Dispose();tips.Dispose();};
            if(loadActive&&File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\Ollama\ollama.exe")))provider.SelectedIndex=Ai.Local;
            if(previous!=null){
                RestoreInterface(previous);
                bill=previous.bill;mechanics=previous.mechanics;stories=previous.stories;writer=previous.writer;
            }
            UpdateOptions();Arrange();RefreshCost();
            if(loadActive&&File.Exists(Install.Active)){
                try{SetPlan(Plan.Load(Install.Active),Lang.T("УСТАНОВЛЕНО","INSTALLED"),false);}
                catch(Exception){SetStatus(Lang.T("Не удалось открыть последнее дерево. Установленные файлы не изменены.","Could not open the last tree. Installed files are unchanged."),true);}
            }
        }
        // Recreate translated WinForms controls without serializing session data.
        // The original window stays alive until its replacement has been shown.
        internal Action<ForgeWindow> ReplaceWindow;
        bool switching;
        void SwitchLanguage(){
            if(pending!=null||switching||ReplaceWindow==null)return;
            bool old=Lang.En;
            timer.Stop();
            ForgeWindow next=null;
            try{
                Lang.Set(!old);
                next=new ForgeWindow(false,this);
                ReplaceWindow(next);
            }catch(Exception e){
                if(next!=null)next.Dispose();
                Lang.Set(old);
                Error(Lang.T("Не удалось сменить язык. ","Could not switch languages. ")+e.Message);
                return;
            }
            switching=true;key.Clear();Close();
        }
        void RestoreInterface(ForgeWindow previous){
            StartPosition=FormStartPosition.Manual;
            Bounds=previous.WindowState==FormWindowState.Normal?previous.Bounds:previous.RestoreBounds;
            WindowState=previous.WindowState;
            seed=previous.seed;lastHint=previous.lastHint;
            prompt.Text=previous.prompt.Text;
            mode.SelectedIndex=previous.mode.SelectedIndex;paths.Text=previous.paths.Text;paths.Tag=previous.paths.Tag;
            count.Text=previous.count.Text;
            country.SelectedIndex=Array.IndexOf(tags,previous.country.SelectedTag);
            if(country.SelectedIndex<0)country.Query=previous.country.Query;
            provider.SelectedIndex=previous.provider.SelectedIndex;
            model.Text=previous.model.Text;key.Text=previous.key.Text;limit.Text=previous.limit.Text;
            runCost=previous.runCost;runUncertain=previous.runUncertain;
            foreach(var pair in new[]{new[]{scenario,previous.scenario},new[]{service,previous.service},new[]{budget,previous.budget},new[]{local,previous.local}}){
                pair[0].Folded=pair[1].Folded;pair[0].Height=pair[0].Folded?RuleSection.Bar:pair[0].Full;
            }
            if(previous.plan!=null){
                SetPlan(previous.plan,previous.dirty?Lang.T("ИЗМЕНЕНО","EDITED"):Lang.T("ПРЕДПРОСМОТР","PREVIEW"),previous.dirty);
                Pick(previous.board.Selected);
            }
            var tree=previous.viewport.AutoScrollPosition;var sidebar=previous.sections.AutoScrollPosition;
            Shown+=delegate{
                viewport.AutoScrollPosition=new Point(-tree.X,-tree.Y);
                sections.AutoScrollPosition=new Point(-sidebar.X,-sidebar.Y);
            };
            SetStatus(Lang.T("Новые сценарии будут на русском. Язык открытого проекта сохранён.","New scenarios will use English. The current project keeps its original language."));
        }
        static string ProjectLanguage(Plan p){
            return p.English?Lang.T("Английский","English"):Lang.T("Русский","Russian");
        }
        async void FindModels(object sender,EventArgs e){
            if(pending!=null||!IsLocal)return;
            var src=new CancellationTokenSource();pending=src;Busy(true);
            SetStatus(Lang.T("Ищу модели в локальной Ollama…","Looking for models in local Ollama..."));
            try{
                var names=await Ollama.Models(src.Token);
                if(IsDisposed||src.IsCancellationRequested)return;
                if(names.Length==0){SetStatus(Lang.T("Список пуст. Скачайте модель командой из блока 'Локальная генерация'.","The list is empty. Download a model using the command in 'Local generation'."),true);return;}
                if(names.Length==1)model.Text=names[0];
                else using(var form=new PaintedDialog{Text=Lang.T("Модели Ollama","Ollama models"),ClientSize=new Size(508,176),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=Theme.F(14),AutoScaleMode=AutoScaleMode.None}){
                    Theme.Label(form,Lang.T("Модели на этом компьютере","Models on this computer"),20,13,461,35,18,true);
                    var list=Theme.List(form,names,22,55,462,Math.Max(0,Array.IndexOf(names,model.Text.Trim())));
                    var ok=Theme.Button(form,Lang.T("Выбрать","Select"),340,113,144,40,true);ok.DialogResult=DialogResult.OK;form.AcceptButton=ok;
                    var cancel=Theme.Button(form,Lang.T("Отмена","Cancel"),207,113,125,40);cancel.DialogResult=DialogResult.Cancel;form.CancelButton=cancel;
                    if(form.ShowDialog(this)==DialogResult.OK)model.Text=list.Text;
                }
                SetStatus(Lang.T("Найдено моделей - ","Models found - ")+names.Length+Lang.T(". Выбрана ",". Selected ")+model.Text+".");
            }catch(OperationCanceledException){if(!IsDisposed)SetStatus(Lang.T("Поиск отменён.","Search cancelled."));}
            catch(InvalidDataException ex){if(!IsDisposed)SetStatus(ex.Message,true);}
            catch(Exception){if(!IsDisposed)SetStatus(Lang.T("Не удалось получить список моделей. Запустите Ollama и повторите поиск.","Could not list models. Start Ollama and try again."),true);}
            finally{pending=null;src.Dispose();if(!IsDisposed){Busy(false);RefreshCost();}}
        }
        void MarkChanged(){
            dirty=true;badge.Text=Lang.T("ИЗМЕНЕНО    /    ","EDITED    /    ")+plan.Tag+"    /    "+plan.Nodes.Count+Lang.T(" ФОК."," FOCUSES");
            Pick(board.Selected);
        }
        void UpdateOptions(){
            eventButton.Text=Lang.T("События и флаги","Events and flags")+(stories.Enabled?"  ·  "+((stories.Domestic?1:0)+(stories.World?1:0)+(stories.Flags?1:0)):"");
            ((GameButton)eventButton).Primary=stories.Enabled;eventButton.Invalidate();
            tips.SetToolTip(eventButton,Lang.T("События, мировые новости, иллюстрации и флаги","Events, world news, pictures and path flags")+(plan==null?"":"\n"+PathFlags.Summary(plan)));
            decisions.Text=Lang.T("Решения и механики","Decisions")+(mechanics.Count>0?"  ·  "+mechanics.Count:"");
            ((GameButton)decisions).Primary=mechanics.Count>0;decisions.Invalidate();
            tips.SetToolTip(decisions,Lang.T("Настройки генерации и решения проекта","Generation settings and project decisions")+(plan==null?"":"\n"+MechanicsDialog.Summary(plan)));
            int active=(writer.LeaderOn?1:0)+(writer.WebOn?1:0)+(writer.PortraitOn?1:0);
            options.Text=Lang.T("Лидер и поиск","Leader and search")+(active==0?"":"  ·  "+active);
            ((GameButton)options).Primary=active>0;options.Invalidate();
            string note=Lang.T("Лидер ","Leader ")+(writer.LeaderOn?Lang.T("вкл.","on"):Lang.T("выкл.","off"))+Lang.T("   ·   поиск ","   ·   search ")+(writer.WebOn?Lang.T("вкл.","on"):Lang.T("выкл.","off"))+Lang.T("   ·   портрет ","   ·   portrait ")+(writer.PortraitOn?Lang.T("вкл.","on"):Lang.T("выкл.","off"));
            tips.SetToolTip(options,note);if(status!=null&&options.Focused)SetStatus(note);
        }
        Label MoneyRow(int y,string label){
            var name=budget.Row(y,label,"",35);
            name.Width=207;
            var value=Theme.Label(name.Parent,"",213,0,185,34,15,true,Theme.Gold);
            value.TextAlign=ContentAlignment.MiddleRight;
            return value;
        }
        void ArrangeSections(){
            sections.SuspendLayout();sections.AutoScrollPosition=Point.Empty;
            bool small=sections.ClientSize.Height<scenario.Height+service.Height+(IsLocal?local:budget).Height+6;
            int y=0;
            foreach(var sec in new[]{scenario,service,IsLocal?local:budget}){sec.Location=new Point(small?0:8,y);y+=sec.Height+3;}
            sections.ResumeLayout(true);
            if(leftRail!=null)leftRail.UpdateTrack();
        }
        void Arrange(){
            int w=ClientSize.Width-L,h=ClientSize.Height,bottom=201;
            side.SetBounds(0,0,L,h);sections.SetBounds(11,51,L-22,h-152);ArrangeSections();
            generate.Top=h-99;status.Top=h-59;
            bool multi=plan!=null&&(plan.Paths>0||plan.Flexible)&&(!plan.Flexible||(plan.Paths==0?plan.Nodes.Count>=6:plan.Nodes.Count-plan.Paths>=7));
            int top=multi?125:92;
            head.SetBounds(L,0,w,top);
            int off=12;
            bool routed=plan!=null&&plan.Paths>0;
            card.TabIndex=0;mapColor.TabIndex=1;politics.TabIndex=2;brief.TabIndex=3;
            foreach(int j in routed?ColumnOrder.Multi:ColumnOrder.Classic){
                int weight=routed?new[]{24,22,22,10,13,9}[j]:new[]{16,18,14,24,16,12}[j];
                int part=(w-24)*weight/100;
                string fullName=(routed?ColumnOrder.Names:Plan.Names)[j];
                jumps[j].Text=routed&&w<862&&j<2?(j==0?Lang.T("Внутр. политика","Domestic"):Lang.T("Внеш. политика","Foreign")):fullName;
                tips.SetToolTip(jumps[j],fullName);
                jumps[j].TabIndex=4+(routed?ColumnOrder.Slot(j):j);
                jumps[j].Visible=multi;jumps[j].SetBounds(off,81,part,33);off+=part;
            }
            title.SetBounds(15,plan!=null?33:26,w-30,plan!=null?29:35);subtitle.SetBounds(17,60,w-34,20);
            bool compact=w<830;
            brief.Width=compact?99:115;
            card.Width=compact?126:145;
            mapColor.Width=compact?110:118;
            politics.Width=compact?130:154;
            brief.Left=w-16-brief.Width;politics.Left=(brief.Visible?brief.Left-5:w-16)-politics.Width;
            mapColor.Left=politics.Left-mapColor.Width-4;
            card.Left=mapColor.Left-card.Width-4;
            badge.Width=Math.Max(0,card.Left-22);
            badge.AutoEllipsis=true;
            if(card.Visible)card.BringToFront();
            if(mapColor.Visible)mapColor.BringToFront();
            if(brief.Visible)brief.BringToFront();
            if(politics.Visible)politics.BringToFront();
            info.SetBounds(L,h-bottom,w,bottom);
            focusDesc.Width=w-34;reward.Width=extra.Width=w-(plan==null?34:210);focusName.Width=w-174;edit.Left=w-141;settings.Left=w-177;
            open.SetBounds(15,154,108,36);save.SetBounds(125,154,119,36);
            restore.SetBounds(w-424,154,260,36);install.SetBounds(w-161,154,145,36);
            viewport.SetBounds(L+2,top,w-4,h-top-bottom);
            board.SizeTo(viewport);
            xRail.UpdateTrack();yRail.UpdateTrack();
        }
        void Requote(object sender,EventArgs e){timer.Stop();timer.Start();}
        void Note(Label label,string help){tips.SetToolTip(label,help);tips.SetToolTip(label.Parent,help);foreach(Control c in label.Parent.Controls)tips.SetToolTip(c,help);}
        void RefreshCost(){
            decimal amount;limitValid=Money.Read(limit.Text,out amount);
            limit.ForeColor=limitValid?Theme.Ink:Theme.C(0xe89479);
            bill.Limit=limitValid?amount:0m;
            current=null;
            string promptText=prompt.Text.Trim();
            try{
                if(country.SelectedIndex<0)throw new InvalidDataException(Lang.T("Выберите страну.","Select a country."));
                if(Amount<5)throw new InvalidDataException(Lang.T("Введите целое число фокусов от 5.","Enter a whole number of at least five focuses."));
                if(Paths<0)throw new InvalidDataException(Lang.T("Укажите хотя бы 2 пути или выберите классический формат для одного пути.","Specify at least two paths or choose classic mode for one path."));
                current=writer.Quote(provider.SelectedIndex,model.Text.Trim(),tags[country.SelectedIndex],promptText.Length==0?"…":promptText,Amount,Paths,seed,bill,mechanics,stories);issue=null;
            }catch(InvalidDataException ex){
                issue=ex.Message;
                estimate.Text=country.SelectedIndex<0?Lang.T("Выберите страну","Select country"):Amount<5?Lang.T("Минимум 5","Minimum 5"):Paths<0||Paths>Amount-2?Lang.T("Проверьте пути","Check paths"):IsLocal?Lang.T("Проверьте модель","Check model"):bill.Rates(provider.SelectedIndex,model.Text.Trim())==null?Lang.T("Уточните тариф","Check pricing"):Lang.T("Проверьте ввод","Check input");
                reserve.Text="-";Note(estimate,issue);Note(reserve,issue);
            }
            if(IsLocal){
                localCalls.Text=current==null?estimate.Text:writer.Calls(Amount,Paths,Ai.Local,model.Text.Trim(),mechanics,prompt.Text.Trim(),stories)+Lang.T(" · до 8 за раз"," · up to 8 per batch");
                tips.SetToolTip(localCalls,current==null?issue:Lang.T("В одной части до 8 фокусов. Для лидера нужен дополнительный локальный запрос.","Each batch contains up to eight focuses. Generating a leader takes an extra local request."));
                return;
            }
            if(current!=null){
                estimate.Text="≈ "+Money.Usd(current.Cost);
                reserve.Text=Money.Usd(Math.Ceiling(current.Reserve*1000000m)/1000000m);
                reserve.ForeColor=current.Fits?Theme.Soft:Theme.C(0xff9579);
                Note(estimate,Lang.T("Запросов к API - ","API requests - ")+writer.Calls(Amount,Paths,provider.SelectedIndex,model.Text.Trim(),mechanics,prompt.Text.Trim(),stories)+". "+(writer.WebOn?Lang.T("Включён поиск. ","Web search enabled. "):"")+(writer.PortraitOn&&!LeaderCommand.HasMain(promptText)?Lang.T("Включён портрет. ","Portrait enabled. "):"")+Lang.T("Вход ≈ ","Input ≈ ")+current.Input+Lang.T(", выход ≈ ",", output ≈ ")+current.Output+Lang.T(" токенов. Итог зависит от ответа."," tokens. Actual cost depends on the response."));
                Note(reserve,Lang.T("Для лимита берём вход с запасом и до ","The reserve includes an input allowance and up to ")+current.MaxOutput+Lang.T(" токенов ответа. Это резерв, а не цена запроса. После ответа неиспользованная часть снова доступна."," output tokens. Unused funds are released after the response."));
            }
            var u=bill.Last;
            last.Text=!runCost.HasValue?"-":Money.Usd(runCost.Value)+(runUncertain?" + ?":"");
            last.ForeColor=runUncertain?Theme.Gold:Theme.Ink;
            Note(last,!runCost.HasValue?Lang.T("Пока запросов не было.","No requests yet."):Lang.T("Сумма за все этапы последней генерации, включая подготовку и портрет.","Total for all stages of the last generation, including preparation and portrait.")+(runUncertain?Lang.T(" Не все расходы подтверждены. Часть лимита осталась в резерве."," Some costs are unconfirmed. Part of the limit remains reserved."):"")+(u==null||u.Uncertain?"":Lang.T(" Последний запрос "," Last request ")+Money.Usd(u.Cost)+"."));
            total.Text=Money.Usd(bill.Spent);total.ForeColor=Theme.Ink;
            available.Text=limitValid?Money.Usd(bill.Remaining):Lang.T("Проверьте лимит","Check limit");
            available.ForeColor=current!=null&&current.Fits?Theme.Mint:Theme.C(0xff9579);
            Note(total,Lang.T("Сумма по ответам API за этот запуск, включая ответы с некорректным деревом. Подробности в разделе 'Тарифы'.","Total cost for this session, including invalid responses. See 'Pricing' for details."));
            Note(available,Lang.T("Из лимита вычтены подтверждённые расходы и резерв ","Confirmed charges and the following reserve are deducted from your limit - ")+Money.Usd(bill.Reserved)+Lang.T(". Баланс аккаунта не запрашивается.",". The editor does not query your account balance."));
        }
        void RestoreFocus(){
            if(pending!=null)return;
            if(!File.Exists(Install.Active)){MessageBox.Show(this,Lang.T("Установленное дерево Focus Forge не найдено. Файлы не изменены.","No installed Focus Forge tree found. Files are unchanged."),Lang.T("Оригинальные фокусы","Original focuses"),MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
            string which="";try{var p=Plan.Load(Install.Active);which=Lang.Country(p.Tag)+"   ·   "+p.Title+"\n\n";}catch(Exception){}
            var question=Lang.T("Вы точно хотите вернуть оригинальные фокусы?\n\n","Restore the original focuses?\n\n")+which+Lang.T("Установленное дерево Focus Forge перейдёт в архив. Решения, события и флаги проекта тоже будут отключены. При следующей новой игре будут действовать обычные фокусы страны, если их не заменяет другой мод.\n\nСохранения не изменятся. Чтобы продолжить прежнюю кампанию, сначала установите её дерево из архива. Перед возвратом закройте HOI4.","The installed Focus Forge tree will be archived. Its decisions, events and flags will also be disabled. New games will use the original focuses unless another mod replaces them.\n\nYour saves are unchanged. Reinstall the archived tree before continuing a previous campaign. Close HOI4 first.");
            if(MessageBox.Show(this,question,Lang.T("Вернуть оригинальные фокусы","Restore original focuses"),MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{
                var file=Install.Restore();
                if(plan!=null)badge.Text=Lang.T("ПРЕДПРОСМОТР    /    ","PREVIEW    /    ")+plan.Tag+"    /    "+plan.Nodes.Count+Lang.T(" ФОК."," FOCUSES");
                SetStatus(Lang.T("В моде больше нет дерева Focus Forge. Предпросмотр остаётся в редакторе.","The Focus Forge tree has been removed from the mod. It remains in the editor."));
                MessageBox.Show(this,Lang.T("Дерево Focus Forge убрано. Для возврата откройте этот проект и нажмите 'Установить'.\n\n","Tree removed. To restore it, open this project and click 'Install'.\n\n")+file,Lang.T("Оригинальные фокусы","Original focuses"),MessageBoxButtons.OK,MessageBoxIcon.Information);
            }catch(Exception e){Error(e.Message);}
        }
        void SetStatus(string message,bool warn=false){status.Text=Lang.Clean(message);status.ForeColor=warn?Theme.Gold:Theme.Soft;tips.SetToolTip(status,status.Text);}
        bool Discard(){
            return !dirty||MessageBox.Show(this,Lang.T("В дереве есть несохранённые изменения. Продолжить без сохранения?","This tree has unsaved changes. Continue without saving?"),"Focus Forge",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        }
        void SetPlan(Plan p,string origin,bool changed){
            p.Check();int imported=Succession.Import(p);
            int pictures=0;
            if(origin==Lang.T("ПРОЕКТ","PROJECT")||origin==Lang.T("УСТАНОВЛЕНО","INSTALLED")){
                country.SelectedIndex=Array.IndexOf(tags,p.Tag);
                pictures=Portraits.Load(p,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"portraits"));
            }
            if(imported>0){
                p.Check();origin=Lang.T("ПРЕДПРОСМОТР","PREVIEW");
                SetStatus(Lang.T("Из текста определены лидеры - ","Leaders detected in the text - ")+imported+Lang.T(". Проверьте их в окне 'Лидеры путей' перед установкой.",". Check them in 'Path leaders' before installing."),true);
            }
            if(pictures>0){
                p.Check();origin=Lang.T("ПРЕДПРОСМОТР","PREVIEW");changed=true;
                SetStatus(Lang.T("Загружено портретов из папки portraits - ","Loaded from the portraits folder - ")+pictures+Lang.T(". Проверь их перед сохранением.",". Review them before saving."),true);
            }
            plan=p;dirty=changed;board.Plan=p;viewport.AutoScrollPosition=Point.Empty;
            UpdateOptions();
            badge.Text=origin+"    /    "+p.Tag+"    /    "+p.Nodes.Count+Lang.T(" ФОК."," FOCUSES");
            title.Text=p.Title;tips.SetToolTip(title,p.Title);
            subtitle.Text=Lang.Country(p.Tag)+"   →   "+(string.IsNullOrEmpty(p.NewName)?Lang.Country(p.Tag):p.NewName)+"   ·   "+Plan.Regimes[p.Regime]+(string.IsNullOrEmpty(p.Party)?"":"   ·   "+p.Party);
            if(p.Paths>0)subtitle.Text=Lang.Country(p.Tag)+Lang.T("   ·   Политических путей ","   ·   Political paths ")+p.Paths+Lang.T("   ·   Сплошная линия - нужны все, пунктир - любой, красная - выбор","   ·   Solid line - all required, dashed - any, red - exclusive");
            subtitle.Text=ProjectLanguage(p)+"   ·   "+subtitle.Text;
            brief.Visible=p.Chief!=null||!String.IsNullOrEmpty(p.Research);
            politics.Text=p.Paths==0?Lang.T("Лидер","Leader"):Lang.T("Лидеры путей","Path leaders");politics.Visible=mapColor.Visible=card.Visible=true;
            tips.SetToolTip(subtitle,subtitle.Text);
            settings.Visible=save.Visible=install.Visible=edit.Visible=true;save.Enabled=install.Enabled=true;Arrange();
            board.SizeTo(viewport);
            if(p.Paths>0&&board.Graph.Last().Group>0)board.MoveToGroup(2);else Pick(0);
            BeginInvokeIfReady();
        }
        void BeginInvokeIfReady(){if(IsHandleCreated)BeginInvoke((Action)(()=>{if(!IsDisposed)board.SizeTo(viewport);}));}
        void Pick(int i){
            if(plan==null||i<0||i>=plan.Nodes.Count)return;
            board.Selected=i;board.Invalidate();
            var f=plan.Nodes[i];int n=plan.N();
            focusName.Text=f.Name+"   ·   "+f.Days+Lang.T(" дн."," d.");
            focusDesc.Text=f.Desc;tips.SetToolTip(focusDesc,f.Desc);tips.SetToolTip(focusName,focusName.Text);
            string abroad=Influence.Describe(f);
            reward.Text=(String.IsNullOrEmpty(abroad)?"":abroad+"   ·   ")+ModWriter.RewardText(f.Reward);
            var decisionsFromFocus=plan.Mechanics.Disabled?new string[0]:plan.Mechanics.Items.Where(a=>a.Unlock==i+1).Select(a=>a.Title).ToArray();
            if(decisionsFromFocus.Length>0)reward.Text=Lang.T("Открывает решения  ·  ","Unlocks decisions  ·  ")+String.Join(", ",decisionsFromFocus)+"   /   "+reward.Text;
            var related=plan.Events.Disabled?new string[0]:plan.Events.Items.Where(a=>a.Focus==i+1).Select(a=>(a.World?Lang.T("Новость","News"):Lang.T("Событие","Event"))+" - "+a.Title).ToArray();
            if(related.Length>0)reward.Text=String.Join(", ",related)+"   /   "+reward.Text;
            string conflict=Wars.Describe(f);
            if(!String.IsNullOrEmpty(conflict))reward.Text=conflict+"   /   "+reward.Text;
            reward.ForeColor=String.IsNullOrEmpty(conflict)?Theme.Mint:Theme.Gold;
            tips.SetToolTip(reward,reward.Text);
            if(plan.Paths>0||plan.Flexible){
                var graph=board.Graph;
                var spot=graph[i];
                int group=spot.Group;
                for(int j=0;j<6;j++){((GameButton)jumps[j]).Primary=j==group;jumps[j].Invalidate();}
                int k=plan.Paths>0?Forge.Layout.Choices(graph).IndexOf(i):-1;
                string msg=(plan.Paths>0?ColumnOrder.Names:Plan.Names)[group]+"   ·   ";
                if(k>=0){
                    string reg=k==0?plan.Regime:plan.Alternatives[k-1].Regime;
                    string state=k==0?plan.NewName:plan.Alternatives[k-1].NewName;
                    var person=plan.LeaderAt(k);
                    msg+=Lang.T("Путь ","Path ")+(k+1)+"   →   "+(person!=null?person.Name+"   /   ":"")+Plan.Regimes[reg]+(String.IsNullOrEmpty(state)?"":"   /   "+state);
                }else if(group==0&&(plan.Paths==0||plan.Shape==0)&&i==(plan.Paths==0&&plan.Shape==1?Transitions.Index(plan):graph.FindLastIndex(a=>a.Group==0)))msg+=plan.Paths==0?(plan.Chief==null?"":plan.Chief.Name+"   /   ")+Plan.Regimes[plan.Regime]:Lang.T("Итог зависит от выбранного политического пути","Outcome depends on the chosen political path");
                else if(spot.Excludes.Count>0)msg+=Lang.T("Исключает ","Excludes ")+String.Join(", ",spot.Excludes.Select(a=>plan.Nodes[a].Name));
                else if(spot.All.Count+spot.Any.Count==0)msg+=Lang.T("Доступен со старта","Available from the start");
                else msg+=(spot.Any.Count>0?Lang.T("Один из вариантов","Any of"):Lang.T("Нужны все","All required"))+ "   /   "+String.Join(", ",spot.All.Concat(spot.Any).Select(a=>plan.Nodes[a].Name));
                if(plan.Paths>0&&group==1&&f.Influences.Any(a=>a.Ideology=="auto"))msg=(plan.Shape==1?
                    Lang.T("После выбора пути   ·   ","After choosing a path   ·   "):
                    Lang.T("После финала внутренней политики   ·   ","After completing domestic politics   ·   "))+msg;
                extra.Text=msg;tips.SetToolTip(extra,msg);return;
            }
            string suffix="";
            if(i==(plan.Shape==1?Transitions.Index(plan):n-1))suffix=Lang.T("Итог политики    ·    ","Political outcome    ·    ")+(plan.Chief==null?"":plan.Chief.Name+"   /   ")+Plan.Regimes[plan.Regime]+(string.IsNullOrEmpty(plan.NewName)?"":"   /   "+plan.NewName);
            if(plan.Tag=="SOV"&&i==Transitions.Index(plan))suffix+=Lang.T("   ·   Конец чисток","   ·   End of the purges");
            if(plan.Tag=="SOV"&&i%n==n-1&&i/n>=2&&i/n<=4)suffix=Lang.T("Снимаются отдельные стартовые штрафы СССР в этой отрасли.","Removes some initial Soviet penalties in this branch.");
            extra.Text=Plan.Names[i/n]+"   /   "+(i%n+1)+Lang.T(" из "," of ")+n+"      "+suffix;tips.SetToolTip(extra,extra.Text);
        }
        void EditNode(){
            if(plan==null||pending!=null)return;int i=board.Selected;
            using(var dialog=new NodeDialog(plan,i)){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                dirty=true;badge.Text=Lang.T("ИЗМЕНЕНО    /    ","EDITED    /    ")+plan.Tag+"    /    "+plan.Nodes.Count+Lang.T(" ФОК."," FOCUSES");
                Pick(i);SetStatus(Lang.T("Изменения видны в редакторе. Для обновления мода нажмите 'Установить'.","Changes are visible in the editor. Click 'Install' to update the mod."));
            }
        }
        void EditPath(){
            if(plan==null||pending!=null)return;
            using(Form dialog=plan.Paths==0?(Form)new PathDialog(plan):new RouteDialog(plan,board.Graph)){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                var selected=board.Selected;int scroll=-viewport.AutoScrollPosition.Y,left=-viewport.AutoScrollPosition.X;
                SetPlan(plan,Lang.T("ИЗМЕНЕНО","EDITED"),true);Pick(selected);viewport.AutoScrollPosition=new Point(left,scroll);
                SetStatus(Lang.T("Параметры пути изменены. Тексты фокусов остаются прежними.","Path settings updated. Focus text stays unchanged."));
            }
        }
        void Error(string msg){
            SetStatus(Lang.T("Действие не выполнено. Проверьте сообщение об ошибке.","Could not complete the action. See the error message."),true);
            MessageBox.Show(this,Lang.Clean(msg),"Focus Forge",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        void OpenPlan(){
            if(!Discard())return;
            using(var f=new OpenFileDialog{Title=Lang.T("Открыть проект Focus Forge","Open Focus Forge project"),Filter=Lang.T("Проекты Focus Forge (*.json)|*.json","Focus Forge projects (*.json)|*.json"),CheckFileExists=true,RestoreDirectory=true}){
                string path=Install.Active;if(path!=null&&Directory.Exists(Path.GetDirectoryName(path)))f.InitialDirectory=Path.GetDirectoryName(path);
                if(f.ShowDialog(this)!=DialogResult.OK)return;
                try{var p=Plan.Load(f.FileName);SetPlan(p,Lang.T("ПРОЕКТ","PROJECT"),false);if(!dirty&&!badge.Text.StartsWith(Lang.T("ПРЕДПРОСМОТР","PREVIEW")))SetStatus(Lang.T("Проект открыт. Просмотр не меняет файлы мода.","Project opened. Previewing leaves mod files unchanged."));}
                catch(Exception ex){Error(Lang.T("Не удалось открыть проект. ","Could not open project. ")+ex.Message);}
            }
        }
        bool SelectWarTarget(Plan p){
            if(!p.NeedsWarTarget)return true;
            using(var dialog=new WarTargetDialog(p)){
                if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
                Wars.Resolve(p,dialog.Target);
                return true;
            }
        }
        bool ReadyForExport(){
            try{
                if(plan.NeedsWarTarget){
                    if(!SelectWarTarget(plan)){SetStatus(Lang.T("Для /war ещё нужно выбрать страну. Дерево остаётся в редакторе.","Choose a target for /war before exporting. Your tree stays in the editor."),true);return false;}
                    MarkChanged();
                }
                Wars.Ready(plan);return true;
            }catch(Exception e){Error(e.Message);return false;}
        }
        void SavePlan(){
            if(plan==null||pending!=null||!ReadyForExport())return;
            using(var f=new SaveFileDialog{Title=Lang.T("Сохранить проект","Save project"),DefaultExt="json",Filter=Lang.T("Проекты Focus Forge (*.json)|*.json","Focus Forge projects (*.json)|*.json"),OverwritePrompt=true,RestoreDirectory=true,FileName="FocusForge-"+plan.Tag+"-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".json"}){
                if(f.ShowDialog(this)!=DialogResult.OK)return;
                try{
                    Install.SaveProject(f.FileName,plan);
                    dirty=false;SetStatus(Lang.T("Проект сохранён без ключа и промпта. Можно открыть его на другом компьютере.","Project saved without your API key or prompt. You can open it on another computer."));
                }catch(Exception ex){Error(ex.Message);}
            }
        }
        void ApplyPlan(){
            if(plan==null||pending!=null||!ReadyForExport())return;
            string summary=String.Join("\n\n",new[]{Lang.T("Язык проекта - ","Project language - ")+ProjectLanguage(plan),MapColors.Summary(plan),Portraits.Summary(plan),Wars.Summary(plan),MechanicsDialog.Summary(plan),PathFlags.Summary(plan),Bookmarks.Summary(plan)}.Where(a=>!String.IsNullOrWhiteSpace(a)));
            string txt=Lang.Country(plan.Tag)+" ("+plan.Tag+") · "+plan.Title+"\n"+plan.Nodes.Count+Lang.T(" фокусов. "," focuses. ")+(plan.Paths>0?Lang.T("Политических путей - ","Political paths - ")+plan.Paths:Plan.Regimes[plan.Regime])+".\n\n"+
            (String.IsNullOrEmpty(summary)?"":summary+"\n\n")+Lang.T("Папка мода\n","Mod folder\n")+Install.Folder+Lang.T("\n\nПроект из предпросмотра заменит предыдущий сценарий Focus Forge для всех новых партий с этим модом. Предыдущая версия сохранится в истории. Перед продолжением закройте HOI4.\n\nУстановить этот сценарий?","\n\nThe previewed project will replace the previous Focus Forge scenario for all new campaigns using this mod. The previous version will be archived. Close HOI4 first.\n\nInstall this scenario?");
            if(MessageBox.Show(this,txt,Lang.T("Установка Focus Forge","Install Focus Forge"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{
                Install.Run(plan);dirty=false;badge.Text=Lang.T("УСТАНОВЛЕНО    /    ","INSTALLED    /    ")+plan.Tag+"    /    "+plan.Nodes.Count+Lang.T(" ФОК."," FOCUSES");
                SetStatus(Lang.T("Готово. Включите Focus Forge в отдельном наборе и начните новую игру в 1936 году.","Done. Enable Focus Forge in a separate playset and start a new 1936 game."));
                MessageBox.Show(this,Lang.T("Откройте лаунчер Paradox и создайте отдельный набор с одним модом '","In the Paradox launcher, create a separate playset containing only the mod '")+Install.DisplayName+Lang.T("'. Начните новую кампанию 1936 года за ","'. Start a new 1936 campaign as ")+Lang.Country(plan.Tag)+" ("+plan.Tag+Lang.T(").\n\nСтарые сохранения оставьте в прежнем наборе модов.",").\n\nKeep your old playset for existing saves."),Lang.T("Сценарий установлен","Scenario installed"),MessageBoxButtons.OK,MessageBoxIcon.Information);
            }catch(Exception ex){Error(ex.Message);}
        }
        void Busy(bool busy){
            foreach(var c in new Control[]{mode,country,count,provider,model,key,prompt,language,card,mapColor,open,edit,settings,prices,limit,restore,options,detect,brief,politics,decisions,commands,eventButton})c.Enabled=!busy;
            paths.Enabled=!busy&&mode.SelectedIndex==0;
            save.Enabled=install.Enabled=!busy&&plan!=null;
            generate.Text=busy?Lang.T("Отменить запрос","Cancel request"):Lang.T("Сгенерировать дерево","Generate tree");
        }
        async void Generate(object sender,EventArgs args){
            if(pending!=null){pending.Cancel();return;}
            if(country.SelectedIndex<0){SetStatus(Lang.T("Выберите страну в списке или введите точный тег.","Select a country from the list or enter an exact tag."),true);country.Select();return;}
            if(string.IsNullOrWhiteSpace(prompt.Text)){SetStatus(Lang.T("Опишите желаемый путь, например Anarchy path. Можно писать по-русски.","Describe the path you want, for example 'Anarchy path'."),true);prompt.Focus();return;}
            if(!IsLocal&&key.Text.Trim().Length<6){SetStatus(Lang.T("Введите API-ключ или выберите локальную генерацию через Ollama.","Enter an API key or select local generation with Ollama."),true);key.Focus();return;}
            RefreshCost();
            if(!IsLocal&&!limitValid){SetStatus(Lang.T("Введите допустимый лимит в долларах.","Enter a valid USD spending limit."),true);limit.Focus();return;}
            if(current==null){SetStatus(issue??Lang.T("Проверьте настройки и тариф.","Check settings and rates."),true);return;}
            if(!current.Fits){SetStatus(Lang.T("Недостаточно лимита для резерва. Сократите дерево или измените лимит. Запрос не отправлен.","Insufficient funds for the reserve. Reduce the tree size or adjust your limit. No request was sent."),true);return;}
            if(!Discard())return;
            int calls=writer.Calls(Amount,Paths,provider.SelectedIndex,model.Text.Trim(),mechanics,prompt.Text.Trim(),stories);
            if(stories.Enabled&&stories.WebImages){
                var request=Lang.T("Разрешить поиск изображений в Wikimedia Commons?\n\nВ интернет будут отправлены поисковые фразы, которые составит модель. Перед установкой проверьте результат в разделе 'События и флаги'.","Allow image search on Wikimedia Commons?\n\nThe search phrases generated by the model will be sent over the internet. Check the results under 'Events and flags' before installing.");
                if(MessageBox.Show(this,request,"Wikimedia Commons",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            }
            if(!IsLocal&&calls>1){
                string details=Lang.T("Фокусов - ","Focuses - ")+Amount+Lang.T(". Политических путей - ",". Political paths - ")+Math.Max(1,Paths)+Lang.T(". Запросов к API - ",". API requests - ")+calls+".\n";
                if(mechanics.Count>0)details+=Lang.T("\nВключены настройки решений и механик - ","\nDecision and mechanics options enabled - ")+mechanics.Count+".";
                if(stories.Enabled)details+=Lang.T("\nСобытия и флаги - дополнительный запрос к модели.","\nEvents and flags - one additional model request.");
                bool named=LeaderCommand.HasMain(prompt.Text);
                if(named)details+=Lang.T("\nПервый лидер задан командой /leader. Для портрета используется локальный файл.","\nThe /leader command sets the first leader. A local file supplies the portrait.");
                else if(writer.LeaderOn)details+=Lang.T("\nИИ придумает лидера для первого пути.","\nThe model will create a leader for the first path.");
                if(writer.WebOn)details+=Lang.T("\nИсторическая справка с веб-поиском OpenRouter.","\nHistorical background via OpenRouter web search.");
                if(writer.PortraitOn&&!named)details+=Lang.T("\nОтдельный портрет FLUX.2 Klein, примерно $0.014.","\nSeparate FLUX.2 Klein portrait, about $0.014.");
                details+=Lang.T("\n\nОбщий прогноз ","\n\nEstimated total ")+Money.Usd(current.Cost)+Lang.T(". Для отправки нужно ",". Required reserve ")+reserve.Text+Lang.T(". При отмене или сбое уже обработанные запросы оплачиваются.\n\nНачать генерацию?",". Completed requests remain billable if you cancel or the process fails.\n\nStart generation?");
                if(MessageBox.Show(this,details,Lang.T("Подтверждение расходов","Confirm spending"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            }
            var src=new CancellationTokenSource();pending=src;Busy(true);SetStatus(Lang.T("Модель строит дерево. Можно отменить ожидание. Файлы мода не меняются.","The model is building your tree. You can cancel while waiting. Mod files are unchanged."));
            decimal before=bill.Spent,held=bill.Reserved;
            try{
                var progress=new Progress<string>(message=>{if(!IsDisposed&&pending==src){SetStatus(message);total.Text=Money.Usd(bill.Spent);available.Text=Money.Usd(bill.Remaining);}});
                var result=await writer.Generate(provider.SelectedIndex,model.Text.Trim(),IsLocal?"":key.Text.Trim(),tags[country.SelectedIndex],prompt.Text.Trim(),Amount,Paths,seed,src.Token,bill,progress,mechanics:mechanics,stories:stories);
                if(!IsDisposed){
                    SelectWarTarget(result);
                    SetPlan(result,Lang.T("СОЗДАНО ИИ","AI GENERATED"),true);seed=(seed+7919)%10000;
                    string cost=IsLocal?Lang.T("Локально, без расходов на API.","Local generation, no API cost."):Lang.T("За генерацию ","Generation cost ")+Money.Usd(bill.Spent-before)+Lang.T(". За сеанс ",". Session total ")+Money.Usd(bill.Spent)+".";
                    string summary=mechanics.Count>0?Lang.T("Решений - ","Decisions - ")+result.Mechanics.Items.Count+Lang.T(", скрыто - ",", hidden - ")+result.Mechanics.Hidden.Count+".":result.Chief==null?Lang.T("Дерево готово.","Tree ready."):Lang.T("Лидер - ","Leader - ")+result.Chief.Name+".";
                    if(stories.Enabled)summary=PathFlags.Summary(result)+" "+Lang.T("Проверьте раздел 'События и флаги'.","Review 'Events and flags'.");
                    var conflicts=Wars.Summary(result);
                    string effect=result.NeedsWarTarget?Lang.T("Выберите цель для /war перед сохранением. ","Choose a target for /war before saving. "):String.IsNullOrEmpty(conflicts)?"":Lang.T("В дереве есть военные конфликты. ","The tree includes armed conflicts. ");
                    SetStatus(effect+(writer.Warning??summary)+" "+cost,writer.Warning!=null||result.NeedsWarTarget);
                    if(!String.IsNullOrEmpty(conflicts))tips.SetToolTip(status,status.Text+"\n"+conflicts);}
            }catch(OperationCanceledException){if(!IsDisposed)SetStatus(src.IsCancellationRequested?(IsLocal?Lang.T("Локальная генерация отменена.","Local generation cancelled."):Lang.T("Ожидание отменено. Сервис мог уже обработать запрос.","Cancelled. The provider may already have processed the request.")):Lang.T("Превышено время ожидания. Попробуйте меньше фокусов.","Timed out. Try fewer focuses."),true);}
            catch(InvalidDataException ex){if(!IsDisposed){RefreshCost();Error(ex.Message+(IsLocal?Lang.T("\n\nОблачные сервисы не использовались.","\n\nNo cloud services were used."):Lang.T("\n\nУчтено за эту попытку ","\n\nAccounted for this attempt ")+Money.Usd(bill.Spent-before)+Lang.T(". За сеанс ",". Session total ")+Money.Usd(bill.Spent)+Lang.T(". Резерв ",". Reserved ")+Money.Usd(bill.Reserved)+"."));}}
            catch(Exception){if(!IsDisposed)Error(IsLocal?Lang.T("Проверьте, что Ollama запущена и выбранная модель поддерживает JSON.","Check that Ollama is running and the selected model supports JSON."):Lang.T("Не удалось связаться с API. Проверьте подключение, провайдера и модель. Файлы мода не менялись.","Could not reach the API. Check the connection, provider and model. Mod files are unchanged."));}
            finally{pending=null;src.Dispose();if(!IsDisposed){
                    if(!IsLocal){runCost=bill.Spent-before;runUncertain=bill.Reserved>held;}Busy(false);RefreshCost();
                    if(!IsLocal&&runUncertain)SetStatus((writer.Warning??Lang.T("Часть расходов не подтверждена.","Some charges are unconfirmed."))+Lang.T(" В резерве "," Reserved ")+Money.Usd(bill.Reserved)+Lang.T(" до конца сеанса."," until the end of the session."),true);
                }}
        }
    }
    internal class PaintedDialog:ForgeForm{protected override void OnPaintBackground(PaintEventArgs e){Skin.Window(e.Graphics,ClientRectangle);}}
    internal class PathDialog:PaintedDialog{
        public PathDialog(Plan p){
            Text=Lang.T("Параметры пути   /   ","Path settings   /   ")+Lang.Country(p.Tag);
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;MaximizeBox=MinimizeBox=false;
            ClientSize=new Size(540,472);BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);AutoScaleMode=AutoScaleMode.None;
            Theme.Label(this,Lang.T("Название дерева","Tree title"),22,14,490,24,14,true);
            var name=Theme.Input(this,p.Title,24,43,492,37);name.MaxLength=85;
            Theme.Label(this,p.Shape==1?Lang.T("После фокуса № ","After focus #")+(Transitions.Index(p)+1):Lang.T("После последнего политического фокуса","After the last political focus"),22,93,490,24,14,true);
            var options=Plan.Regimes.Keys.ToList();
            var regime=Theme.List(this,options.Select(k=>Plan.Regimes[k]).ToArray(),24,123,492,options.IndexOf(p.Regime));
            Theme.Label(this,Lang.T("Новое название страны","New country name"),22,168,490,24,14,true);
            var state=Theme.Input(this,p.NewName,24,197,492,37);state.MaxLength=80;
            Theme.Label(this,Lang.T("Новое название партии","New party name"),22,246,492,24,14,true);
            var party=Theme.Input(this,p.Party,24,275,492,37);party.MaxLength=75;
            Theme.Label(this,Lang.T("Пустое поле сохраняет игровое название. Анархизм относится к нейтралитету. При наличии ИИ-лидера он возглавит страну. Проверьте, что сюжет фокусов соответствует выбранной власти.","Leave a field empty to keep its in-game name. Anarchism counts as non-aligned. If present, the generated leader will take office. Check that the story matches your government."),22,321,495,70,14,false,Theme.Soft);
            var ok=Theme.Button(this,Lang.T("Применить","Apply"),373,405,143,42,true);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),250,405,112,42);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            ok.Click+=delegate{
                try{
                    string t=Plan.Clean(name.Text,85),c=Plan.Clean(state.Text,80,true),a=Plan.Clean(party.Text,75,true);
                    p.Title=t;p.NewName=c;p.Party=a;p.Regime=options[regime.SelectedIndex];DialogResult=DialogResult.OK;
                }catch(Exception e){MessageBox.Show(this,Lang.Clean(e.Message),Lang.T("Проверьте названия","Check names"));}
            };
        }
    }
    internal class NodeDialog:PaintedDialog{
        public NodeDialog(Plan plan,int index){
            var node=plan.Nodes[index];Text=Lang.T("Фокус ","Focus ")+(index+1)+"  /  "+(plan.Paths==0?Plan.Names:ColumnOrder.Names)[plan.Paths==0&&!plan.Flexible?index/plan.N():plan.LayoutInfo()[index].Group];
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;MaximizeBox=MinimizeBox=false;
            ClientSize=new Size(560,574);BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);AutoScaleMode=AutoScaleMode.None;
            Theme.Label(this,Lang.T("Название","Name"),22,16,300,26,14,true);
            var name=Theme.Input(this,node.Name,24,47,512,37);name.MaxLength=55;
            Theme.Label(this,Lang.T("Описание","Description"),22,98,400,25,14,true);
            var desc=Theme.Input(this,node.Desc,24,128,512,144,true);desc.MaxLength=420;
            Theme.Label(this,Lang.T("Награда","Reward"),22,285,365,22,14,true);
            Theme.Label(this,Lang.T("Дней","Days"),440,285,85,22,14,true);
            var keys=ModWriter.Rewards.Keys.ToList();if(plan.Paths>0)keys.AddRange(Extras.Rewards.Keys);
            var reward=Theme.List(this,keys.Select(k=>ModWriter.RewardText(k)).ToArray(),24,313,403,keys.IndexOf(node.Reward));reward.DropDownWidth=470;
            var days=Theme.List(this,new[]{"35","49","70"},442,313,94,Array.IndexOf(new[]{35,49,70},node.Days));
            Theme.Label(this,Lang.T("Значок фокуса","Focus icon"),22,356,360,24,14,true);
            var codes=IconPicker.Catalog.OrderBy(k=>k.Value,StringComparer.CurrentCultureIgnoreCase).Select(k=>k.Key).ToList();
            var labels=codes.Select(k=>IconPicker.Catalog[k]).ToList();labels.Insert(0,Lang.T("Автоподбор по тексту и награде","Match to text and reward"));
            var icon=Theme.List(this,labels.ToArray(),24,385,403,codes.IndexOf(node.Icon)+1);
            icon.DropDownWidth=466;
            var preview=new MetalPanel("row");preview.SetBounds(439,357,97,76);Controls.Add(preview);
            preview.Paint+=delegate(object o,PaintEventArgs e){
                var temp=new Focus{Name=name.Text,Desc=desc.Text,Reward=keys[reward.SelectedIndex],Icon=icon.SelectedIndex>0?codes[icon.SelectedIndex-1]:null};
                Skin.Sprite(e.Graphics,ModWriter.PreviewIcon(temp),new Rectangle(9,3,78,69));
            };
            icon.SelectedIndexChanged+=delegate{preview.Invalidate();};
            name.TextChanged+=delegate{preview.Invalidate();};desc.TextChanged+=delegate{preview.Invalidate();};
            reward.SelectedIndexChanged+=delegate{preview.Invalidate();};
            var draft=new List<Influence>(node.Influences??new List<Influence>());
            var abroad=Theme.Button(this,Lang.T("Влияние за рубежом  ·  ","Foreign influence  ·  ")+draft.Count,24,449,251,42);
            abroad.Click+=delegate{
                using(var d=new InfluenceDialog(plan,draft)){
                    if(d.ShowDialog(this)==DialogResult.OK)abroad.Text=Lang.T("Влияние за рубежом  ·  ","Foreign influence  ·  ")+draft.Count;
                }
            };
            var conflict=new Focus{CivilWar=node.CivilWar,WarTargets=new List<string>(node.WarTargets??new List<string>())};
            var war=Theme.Button(this,"",284,449,252,42);
            Action describe=delegate{
                int active=conflict.WarTargets.Count+(String.IsNullOrEmpty(conflict.CivilWar)?0:1);
                war.Text=Lang.T("Военные конфликты  ·  ","Armed conflicts  ·  ")+active;
                ((GameButton)war).Primary=active>0;war.Invalidate();
            };
            describe();
            war.Click+=delegate{
                using(var d=new WarDialog(plan,conflict)){
                    if(d.ShowDialog(this)==DialogResult.OK)describe();
                }
            };
            var ok=Theme.Button(this,Lang.T("Применить","Apply"),393,507,143,42,true);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),270,507,112,42);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            ok.Click+=delegate{
                var f=new Focus{CivilWar=conflict.CivilWar,WarTargets=conflict.WarTargets,Influences=draft,Name=name.Text,Desc=desc.Text,Reward=keys[reward.SelectedIndex],Days=int.Parse(days.Text),Icon=icon.SelectedIndex>0?codes[icon.SelectedIndex-1]:null};
                try{plan.Nodes[index]=f;plan.Check();if(f.WarTargets.Count>0)plan.NeedsWarTarget=false;DialogResult=DialogResult.OK;}
                catch(Exception e){plan.Nodes[index]=node;MessageBox.Show(this,Lang.Clean(e.Message),Lang.T("Проверьте фокус","Check focus details"));}
            };
        }
    }
    internal sealed class MapColorDialog:PaintedDialog{
        internal MapColorDialog(Plan p,int path=0){
            Text=Lang.T("Цвет карты","Map color")+"   /   "+Lang.Country(p.Tag);
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=MinimizeBox=false;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(610,380);Font=Theme.F(14);BackColor=Theme.Panel;ForeColor=Theme.Ink;
            int n=Math.Max(1,p.Paths);
            string[] colors=Enumerable.Range(0,n).Select(i=>p.MapColor(i)??"").ToArray();
            var choices=p.Paths>0?Forge.Layout.Choices(p.LayoutInfo()):null;
            var captions=Enumerable.Range(0,n).Select(i=>choices==null?p.Title:(i+1)+"   /   "+p.Nodes[choices[i]].Name).ToArray();
            Theme.Label(this,Lang.T("Политический путь","Political path"),22,15,557,25,16,true);
            var route=Theme.List(this,captions,23,48,564,Math.Max(0,Math.Min(n-1,path)));route.Enabled=n>1;
            var swatch=new Panel{BorderStyle=BorderStyle.FixedSingle};
            swatch.SetBounds(23,105,114,80);Controls.Add(swatch);
            var none=Theme.Label(swatch,Lang.T("Исходный","Original"),1,1,110,76,15,true);
            none.TextAlign=ContentAlignment.MiddleCenter;
            Theme.Label(this,Lang.T("Цвет HEX","Hex color"),156,100,173,29,15,true);
            var hex=Theme.Input(this,"",157,137,156,39);
            hex.AccessibleName=Lang.T("Цвет карты в формате HEX","Map hex color");hex.MaxLength=7;
            var choose=Theme.Button(this,Lang.T("Выбрать цвет","Pick color"),326,104,261,40);
            var preset=Theme.Button(this,Lang.T("По режиму","By regime"),326,149,130,38);
            var clear=Theme.Button(this,Lang.T("Исходный","Original"),459,149,128,38);
            var hint=Theme.Label(this,"",22,196,566,33,14,false,Theme.Gold);
            Theme.Label(this,Lang.T("Цвет применяется в игре при смене власти. Пустое поле оставляет цвет игры. Настройки сохраняются отдельно для каждого пути.","The map color changes when the new government takes office. Leave the field empty to keep the game color. Each path has its own setting."),22,232,565,59,15,false,Theme.Soft);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),299,312,124,43);
            var ok=Theme.Button(this,Lang.T("Применить","Apply"),432,312,155,43,true);
            CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
            Func<string,bool> valid=value=>value==""||System.Text.RegularExpressions.Regex.IsMatch(value,@"^#[a-fA-F0-9]{6}$");
            Func<string,string> normalize=text=>{
                string raw=(text??"").Trim().ToUpperInvariant();
                return raw!=""&&!raw.StartsWith("#")?"#"+raw:raw;
            };
            Action update=delegate{
                int selected=route.SelectedIndex;
                string current=colors[selected]=normalize(hex.Text);
                bool good=valid(current);
                none.Visible=current=="";
                swatch.BackColor=good&&current!=""?ColorTranslator.FromHtml(current):Theme.Block;
                int bad=Array.FindIndex(colors,c=>!valid(c));
                hex.ForeColor=good?Theme.Ink:Theme.Gold;
                hint.Text=bad<0?Lang.T("Например, #597EA6","For example, #597EA6"):Lang.T("Укажите 6 цифр HEX для пути ","Enter a six-digit hex color for path ")+(bad+1)+".";
                ok.Enabled=bad<0;
            };
            Action load=delegate{hex.Text=colors[route.SelectedIndex];update();};
            route.SelectedIndexChanged+=delegate{load();};
            hex.TextChanged+=delegate{update();};
            clear.Click+=delegate{hex.Clear();};
            preset.Click+=delegate{hex.Text=MapColors.Default(p,route.SelectedIndex);};
            choose.Click+=delegate{
                using(var dialog=new ColorDialog{FullOpen=true,Color=swatch.BackColor}){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    hex.Text="#"+(dialog.Color.ToArgb()&0xffffff).ToString("X6");
                }
            };
            ok.Click+=delegate{
                if(!colors.All(valid))return;
                for(int i=0;i<n;i++)p.SetMapColor(i,colors[i]);
                DialogResult=DialogResult.OK;
            };
            load();
        }
    }
    internal sealed class ForgeContext:ApplicationContext{
        public ForgeContext():base(new ForgeWindow()){
            Attach((ForgeWindow)MainForm);
        }
        void Attach(ForgeWindow current){
            current.ReplaceWindow=next=>{
                Attach(next);
                MainForm=next;
                try{next.Show();}
                catch{MainForm=current;throw;}
            };
        }
    }
    internal static class Program {
        [STAThread] static void Main(){
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var context=new ForgeContext())Application.Run(context);
        }
    }
}
