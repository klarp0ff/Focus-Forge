using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Forge {
    internal sealed class PoliticsDialog : PaintedDialog {
        readonly Plan plan;
        readonly Leader[] draft;
        readonly List<int> choices;
        readonly ComboBox paths;
        readonly TextBox name,bio;
        readonly CheckBox female;
        readonly Label party,placeholder,status;
        readonly PictureBox photo;
        readonly Button clearArt;
        int current=-1;

        static Leader Copy(Leader leader){
            if(leader==null)return new Leader();
            var copy=new Leader{Name=leader.Name,Bio=leader.Bio,Female=leader.Female,Appearance=leader.Appearance};
            copy.CopyArt(leader);
            return copy;
        }
        public PoliticsDialog(Plan p,int pathIndex=0){
            plan=p;
            var graph=p.LayoutInfo();
            choices=p.Paths>0?Forge.Layout.Choices(graph):new List<int>{p.Shape==1?Transitions.Index(p):graph==null?p.N()-1:graph.FindLastIndex(s=>s.Group==0)};
            draft=Enumerable.Range(0,choices.Count).Select(i=>Copy(p.LeaderAt(i))).ToArray();
            Text=Lang.T("Лидеры путей   /   ","Path leaders   /   ")+Lang.Country(p.Tag);
            FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=MinimizeBox=false;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(714,579);BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            Theme.Label(this,Lang.T("Лидеры политических путей","Political path leaders"),20,12,674,33,20,true).TextAlign=ContentAlignment.MiddleCenter;
            Theme.Label(this,Lang.T("Фокус передачи власти","Focus that transfers power"),21,50,671,24,14,true);
            var titles=choices.Select((id,i)=>(p.Paths>0?(i+1)+".  ":"")+p.Nodes[id].Name).ToArray();
            paths=Theme.List(this,titles,21,79,672);
            paths.AccessibleName=Lang.T("Политический путь","Political path");paths.Enabled=choices.Count>1;
            party=Theme.Label(this,"",22,116,670,25,14,false,Theme.Gold);
            var frame=new MetalPanel("field");frame.SetBounds(21,151,172,226);Controls.Add(frame);
            photo=new PictureBox{AccessibleName=Lang.T("Портрет лидера","Leader portrait"),TabStop=false,BackColor=Theme.Block,SizeMode=PictureBoxSizeMode.Zoom};
            photo.SetBounds(8,8,156,210);frame.Controls.Add(photo);
            placeholder=Theme.Label(frame,Lang.T("Нет портрета\n\nВ игре появится\nстандартный\nсилуэт","No portrait\n\nThe game will use\nthe default\nsilhouette"),8,8,156,210,15,true,Theme.Gold);
            placeholder.TextAlign=ContentAlignment.MiddleCenter;placeholder.BringToFront();
            var load=Theme.Button(this,Lang.T("Выбрать портрет","Choose portrait"),21,382,172,36);
            var search=Theme.Button(this,Lang.T("Найти фото","Find photo"),21,420,172,34);
            clearArt=Theme.Button(this,Lang.T("Убрать портрет","Remove portrait"),21,457,172,34);
            Theme.Label(this,Lang.T("Имя лидера","Leader name"),211,147,255,26,14,true);
            female=new CheckBox{Text=Lang.T("Женщина","Female"),AccessibleName=Lang.T("Женщина","Female"),ForeColor=Theme.Ink,BackColor=Color.Transparent,Font=Theme.F(14),FlatStyle=FlatStyle.Flat};
            female.SetBounds(585,146,109,27);Controls.Add(female);
            name=Theme.Input(this,"",211,178,482,39);
            name.MaxLength=60;name.AccessibleName=Lang.T("Имя лидера","Leader name");name.ForeColor=Theme.Gold;
            Theme.Label(this,Lang.T("Биография","Biography"),211,230,260,25,14,true);
            var length=Theme.Label(this,"",555,230,137,25,13,false,Theme.Sub);
            length.TextAlign=ContentAlignment.MiddleRight;
            bio=Theme.Input(this,"",211,260,482,116,true);
            bio.MaxLength=400;bio.AccessibleName=Lang.T("Биография","Biography");bio.ScrollBars=ScrollBars.Vertical;
            bio.TextChanged+=delegate{length.Text=bio.TextLength+" / 400";};
            Theme.Label(this,Lang.T("Если оставить биографию пустой, в неё попадёт описание фокуса.\nПортрет из PNG или JPEG сохранится в проекте. Размер в игре - 156 × 210.","A blank biography will use the focus description.\nYour PNG or JPEG is saved with the project at 156 x 210 pixels."),211,380,481,48,13,false,Theme.Soft);
            status=Theme.Label(this,"",211,428,482,31,13,false,Theme.Mint);
            Theme.Label(this,Lang.T("При открытии и генерации ищем файл portraits/Имя Фамилия.png рядом с программой. Имя для поиска в Wikimedia Commons отправляется после подтверждения.",
                "For automatic loading, place portraits/Full Name.png next to the app. Photo search sends the name to Wikimedia Commons only after confirmation."),211,455,481,51,13,false,Theme.Soft);
            Theme.Line(this,20,508,674);
            var clear=Theme.Button(this,Lang.T("Очистить путь","Clear leader"),21,522,172,39);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),404,522,126,39);
            var apply=Theme.Button(this,Lang.T("Применить","Apply"),540,522,153,39,true);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            name.TextChanged+=delegate{Describe();};
            paths.SelectedIndexChanged+=delegate{SwitchPath(paths.SelectedIndex);};
            load.Click+=delegate{ChooseArt();};
            search.Click+=delegate{
                using(var dialog=new PortraitSearchDialog(name.Text)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    draft[current].CopyArt(dialog.Result);
                    ShowArt();
                }
            };
            clearArt.Click+=delegate{draft[current].CopyArt(null);ShowArt();};
            clear.Click+=delegate{
                draft[current]=new Leader();name.Clear();bio.Clear();female.Checked=false;
                ShowArt();Describe();name.Focus();
            };
            apply.Click+=delegate{Save();};
            paths.SelectedIndex=Math.Max(0,Math.Min(choices.Count-1,pathIndex));
            if(current<0)SwitchPath(paths.SelectedIndex);
            length.Text=bio.TextLength+" / 400";
            ActiveControl=paths.Enabled?(Control)paths:name;
        }

        void Describe(){
            status.Text=string.IsNullOrWhiteSpace(name.Text)?Lang.T("На этом пути игра сама определит лидера.","The game will choose the leader for this path."):Lang.T("Лидер вступит в должность при завершении выбранного фокуса.","The leader takes office when the selected focus is complete.");
        }
        void Store(){
            if(current<0)return;
            draft[current].Name=name.Text;draft[current].Bio=bio.Text;draft[current].Female=female.Checked;
        }
        void SwitchPath(int index){
            if(index<0)return;
            Store();current=index;
            var entry=draft[index];
            string regime=index==0?plan.Regime:plan.Alternatives[index-1].Regime;
            string faction=index==0?plan.Party:plan.Alternatives[index-1].Party;
            party.Text=Plan.Regimes[regime]+(string.IsNullOrWhiteSpace(faction)?"":"   ·   "+faction);
            name.Text=entry.Name??"";bio.Text=entry.Bio??"";female.Checked=entry.Female;
            name.Select(0,0);bio.Select(0,0);
            ShowArt();Describe();
        }
        void ShowArt(){
            Image old=photo.Image;photo.Image=draft[current].Preview();
            if(old!=null)old.Dispose();
            placeholder.Visible=photo.Image==null;clearArt.Enabled=photo.Visible=photo.Image!=null;
        }
        void ChooseArt(){
            using(var chooser=new OpenFileDialog{Title=Lang.T("Выберите свой портрет","Choose your portrait"),Filter=Lang.T("Портреты PNG и JPEG|*.png;*.jpg;*.jpeg","PNG and JPEG portraits|*.png;*.jpg;*.jpeg"),RestoreDirectory=true}){
                if(chooser.ShowDialog(this)!=DialogResult.OK)return;
                try{
                    if(new FileInfo(chooser.FileName).Length>64L*1024*1024)
                        throw new InvalidDataException(Lang.T("Выберите изображение до 64 МБ.","Choose an image up to 64 MB."));
                    using(var dialog=new PortraitSearchDialog(File.ReadAllBytes(chooser.FileName))){
                        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                        draft[current].CopyArt(dialog.Result);
                    }
                    ShowArt();
                }catch(Exception ex){
                    MessageBox.Show(this,ex.Message,Lang.T("Не удалось открыть портрет","Could not open the portrait"),MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
            }
        }
        void Save(){
            Store();
            // Validate a detached plan to keep other paths, portraits and original
            // outcomes intact if validation fails or the user cancels the dialog.
            var result=new Plan{Paths=plan.Paths,Party=plan.Party,NewName=plan.NewName,Regime=plan.Regime};
            int index=0;
            try{
                for(;index<draft.Length;index++){
                    var leader=Copy(draft[index]);
                    if(string.IsNullOrWhiteSpace(leader.Name)){
                        if(leader.HasImage || !string.IsNullOrWhiteSpace(leader.Bio))
                            throw new InvalidDataException(Lang.T("Укажите имя лидера или очистите путь.","Enter the leader name or clear the path."));
                        continue;
                    }
                    if(string.IsNullOrWhiteSpace(leader.Bio))leader.Bio=Succession.Bio(plan.Nodes[choices[index]].Desc);
                    leader.Validate();
                    result.SetLeader(index,leader);
                }
                if(plan.Paths>0){
                    result.Alternatives=plan.Alternatives.Select(a=>new Outcome{Party=a.Party,NewName=a.NewName,Regime=a.Regime}).ToList();
                    Separate.CheckOutcomes(result);
                }
                plan.Chief=result.Chief;
                plan.OtherLeaders=result.OtherLeaders;
                plan.LeadersReviewed=true;
                DialogResult=DialogResult.OK;
            }catch(InvalidDataException ex){
                if(index<draft.Length)paths.SelectedIndex=index;
                MessageBox.Show(this,ex.Message,Lang.T("Проверьте лидеров","Check the leaders"),MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        protected override void Dispose(bool disposing){
            if(disposing && photo!=null && photo.Image!=null){
                Image image=photo.Image;photo.Image=null;image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
