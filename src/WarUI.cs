using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace Forge {
    internal class WarForm:PaintedDialog {
        protected static readonly string[] Sides={"","auto","communism","democratic","neutrality","fascism"};
        protected static string[] SideNames{get{return new[]{Lang.T("Не начинать","Disabled"),Lang.T("Автоматически","Automatic"),Lang.T("Коммунизм","Communism"),Lang.T("Демократия","Democracy"),Lang.T("Нейтралитет","Non-aligned"),Lang.T("Фашизм","Fascism")};}}
        protected WarForm(string caption,int height){
            Text=caption;AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=MinimizeBox=false;BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            ClientSize=new Size(676,height);
        }
        protected CountrySearch Search(string home,int y,int width,bool example=false){
            var tags=Countries.All.Keys.Where(tag=>tag!=home).OrderBy(CountrySearch.LabelFor,StringComparer.CurrentCultureIgnoreCase).ToArray();
            var country=new CountrySearch(this,tags,25,y,width);
            country.SelectedIndex=example?Array.IndexOf(tags,home=="FRA"?"GER":"FRA"):-1;
            return country;
        }
        protected void Cancel(string caption,int x,int y,int width){
            var b=Theme.Button(this,caption,x,y,width,40);
            b.DialogResult=DialogResult.Cancel;CancelButton=b;
        }
    }

    internal sealed class CommandDialog:WarForm {
        public string Command{get;private set;}
        public CommandDialog(string home):base(Lang.T("Команды сценария","Scenario commands"),567){
            Theme.Label(this,Lang.T("Выберите команду, чтобы добавить её в конец замысла.","Choose a command to append it to the scenario."),23,11,626,30,16,true);
            Theme.Label(this,Lang.T("Объявить войну","Declare war"),23,52,626,27,17,true);
            var country=Search(home,88,286,true);
            var explicitWar=Theme.Button(this,"",325,84,184,40,true);
            Action label=delegate{
                explicitWar.Enabled=country.SelectedTag!=null;
                explicitWar.Text="/war "+(country.SelectedTag??"...");
            };
            label();country.SelectedIndexChanged+=delegate{label();};
            explicitWar.Click+=delegate{Choose("/war "+country.SelectedTag);};
            var war=Theme.Button(this,"/war",517,84,136,40);
            war.Click+=delegate{Choose("/war");};
            Theme.Label(this,Lang.T("С тегом страна задана точно. Без тега цель берётся из замысла или ответа ИИ. Если цель не определена, редактор предложит выбрать её.","A tag sets the target directly. Without one, the target comes from your scenario or the AI response. If neither identifies a country, the editor will ask you to choose one."),24,128,628,47,14,false,Theme.Soft);
            Theme.Line(this,24,186,627);
            Theme.Label(this,Lang.T("Начать гражданскую войну","Start a civil war"),23,197,626,28,17,true);
            var side=Theme.List(this,SideNames.Skip(2).ToArray(),25,234,203);
            side.AccessibleName=Lang.T("Идеология повстанцев","Rebel ideology");
            var civilSide=Theme.Button(this,"/civilwar communism",238,230,271,40,true);
            side.SelectedIndexChanged+=delegate{civilSide.Text="/civilwar "+Sides[side.SelectedIndex+2];};
            civilSide.Click+=delegate{Choose(civilSide.Text);};
            var civil=Theme.Button(this,"/civilwar",517,230,136,40);
            civil.Click+=delegate{Choose("/civilwar");};
            Theme.Label(this,Lang.T("Если выбранная идеология уже у власти, повстанцам назначается другая. Команда /civilwar сама выберет противников правительства.","If this ideology is already in power, the rebels receive another one. Use /civilwar alone to let the editor choose the opposing side."),24,274,628,49,14,false,Theme.Soft);
            Theme.Line(this,24,329,627);
            Theme.Label(this,Lang.T("Назначить лидера","Appoint a leader"),23,338,626,28,17,true);
            var leader=Theme.Input(this,"",25,374,480,37);
            leader.AccessibleName=Lang.T("Имя лидера и источник","Leader name and source");
            var assign=Theme.Button(this,"/leader",517,372,136,40,true);
            assign.Enabled=false;
            leader.TextChanged+=delegate{assign.Enabled=!String.IsNullOrWhiteSpace(leader.Text);};
            assign.Click+=delegate{
                string command="/leader "+leader.Text.Trim();
                try{LeaderCommand.Parse(command);Choose(command);}
                catch(System.IO.InvalidDataException ex){MessageBox.Show(this,ex.Message,"/leader",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            };
            leader.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;if(assign.Enabled)assign.PerformClick();}
            };
            Theme.Label(this,Lang.T("Введите имя и фамилию. Источник можно добавить после from. Для другого пути укажите его номер перед именем, например 2 Анна Волкова.",
                "Enter a full name. Add an optional source after from. To target a different path, prefix the name with its number, for example 2 Anna Volkova."),24,414,628,52,14,false,Theme.Soft);
            Theme.Label(this,Lang.T("Эффекты срабатывают при завершении фокуса, если условия войны выполнены. Их можно изменить в окне фокуса.","War effects trigger when a focus finishes and all conditions are met. Edit them in the focus window."),24,471,458,70,14,false,Theme.Gold);
            Cancel(Lang.T("Закрыть","Close"),502,495,150);
        }
        void Choose(string command){Command=command;DialogResult=DialogResult.OK;}
    }

    internal sealed class WarTargetDialog:WarForm {
        public string Target{get;private set;}
        public WarTargetDialog(Plan p):base(Lang.T("Выбор цели для /war","Choose a target for /war"),258){
            Theme.Label(this,Lang.T("Кому объявит войну ","Which country should ")+Lang.Country(p.Tag)+Lang.T("?"," declare war on?"),23,15,628,32,18,true);
            Theme.Label(this,Lang.T("В замысле и ответе ИИ не удалось определить страну. Введите название или тег, чтобы добавить эффект в готовое дерево.","Neither the scenario nor the AI response identified a target. Enter a country name or tag to add the effect to the existing tree."),24,52,626,47,14,false,Theme.Soft);
            var country=Search(p.Tag,111,625);
            Theme.Label(this,Lang.T("Можно отложить выбор до сохранения или установки сценария.","You can choose later, before saving or installing this scenario."),24,166,320,69,14,false,Theme.Gold);
            Cancel(Lang.T("Позже","Later"),353,187,127);
            var ok=Theme.Button(this,Lang.T("Выбрать","Select"),488,187,164,40,true);
            ok.Enabled=false;country.SelectedIndexChanged+=delegate{ok.Enabled=country.SelectedTag!=null;};
            ok.Click+=delegate{Target=country.SelectedTag;DialogResult=DialogResult.OK;};
            AcceptButton=ok;
        }
    }

    internal sealed class WarDialog:WarForm {
        public WarDialog(Plan p,Focus draft):base(Lang.T("Военные конфликты","Wars and civil wars"),513){
            var targets=new List<string>(draft.WarTargets??new List<string>());
            Theme.Label(this,Lang.T("Объявить войну после завершения фокуса","Declare war on completion"),23,14,628,30,17,true);
            var country=Search(p.Tag,53,331);
            var add=Theme.Button(this,Lang.T("Добавить","Add"),365,49,138,40);
            var remove=Theme.Button(this,Lang.T("Убрать","Remove"),511,49,141,40);
            var hint=Theme.Label(this,Lang.T("Введите тег или название страны. Можно выбрать несколько целей.","Enter a country name or tag. You can select multiple targets."),24,90,628,28,14,false,Theme.Soft);
            var pane=new MetalPanel("field");pane.SetBounds(23,126,630,115);Controls.Add(pane);
            var list=new ListBox{IntegralHeight=false,HorizontalScrollbar=true,BackColor=Theme.Block,ForeColor=Theme.Ink,Font=Theme.F(15),BorderStyle=BorderStyle.None};
            list.SetBounds(10,9,610,96);pane.Controls.Add(list);
            var empty=Theme.Label(pane,Lang.T("Нет целей для объявления войны","No war targets"),15,30,600,52,14,false,Theme.Sub);
            empty.TextAlign=ContentAlignment.MiddleCenter;empty.BringToFront();
            Action refresh=delegate{
                list.Items.Clear();
                foreach(string tag in targets)list.Items.Add(CountrySearch.LabelFor(tag));
                empty.Visible=targets.Count==0;remove.Enabled=false;country.SelectedIndex=-1;
            };
            list.SelectedIndexChanged+=delegate{remove.Enabled=list.SelectedIndex>=0;};
            remove.Click+=delegate{if(list.SelectedIndex>=0){targets.RemoveAt(list.SelectedIndex);refresh();}};
            Func<bool> commit=delegate{
                var tag=country.SelectedTag;
                if(tag==null){hint.Text=Lang.T("Выберите страну из списка.","Select a country from the list.");hint.ForeColor=Theme.Gold;return false;}
                if(targets.Contains(tag)){hint.Text=Lang.T("Эта страна уже есть в списке.","This country is already on the list.");hint.ForeColor=Theme.Gold;return false;}
                targets.Add(tag);refresh();
                hint.Text=Lang.T("Целей в списке - ","Targets selected - ")+targets.Count+Lang.T(". Можно добавить ещё одну страну.",". You can add another country.");hint.ForeColor=Theme.Mint;return true;
            };
            add.Click+=delegate{commit();};
            refresh();
            Theme.Label(this,Lang.T("Гражданская война","Civil war"),23,256,627,30,17,true);
            Theme.Label(this,Lang.T("Идеология повстанцев","Rebel ideology"),24,299,246,32,15,true);
            var side=Theme.List(this,SideNames,276,299,375,Math.Max(0,Array.IndexOf(Sides,draft.CivilWar??"")));
            side.AccessibleName=Lang.T("Идеология повстанцев","Rebel ideology");
            Theme.Label(this,Lang.T("Если выбранная идеология уже у власти, повстанцам назначается другая. Одним фокусом можно начать и внешнюю, и гражданскую войну.","If this ideology is already in power, the rebels receive another one. A single focus can start both an international war and a civil war."),24,345,628,59,14,false,Theme.Soft);
            Theme.Label(this,Lang.T("Чтобы сохранить изменения, примените их также в окне фокуса.","Apply your changes in the focus window as well to save them."),24,426,326,65,14,false,Theme.Gold);
            Cancel(Lang.T("Отмена","Cancel"),357,445,126);
            var ok=Theme.Button(this,Lang.T("Применить","Apply"),490,445,162,40,true);
            ok.Click+=delegate{
                if(!String.IsNullOrWhiteSpace(country.Controls.OfType<TextBox>().Single().Text)&&!commit())return;
                draft.WarTargets=targets;draft.CivilWar=Sides[side.SelectedIndex];DialogResult=DialogResult.OK;
            };
        }
    }
}
