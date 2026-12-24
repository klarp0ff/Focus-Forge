using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Collections.Generic;
namespace Forge {
    internal sealed class MediaPicker:PaintedDialog {
        readonly bool flag,world,online;
        readonly TextBox terms,credits;
        readonly PictureBox view;
        readonly Button search,use,back,next;
        readonly TrackBar zoom,x,y;
        readonly Label status;
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=140};
        List<PortraitCandidate> found=new List<PortraitCandidate>();
        byte[] current;
        int index=-1;
        bool busy;
        MediaArt result;
        internal static MediaArt Choose(IWin32Window owner,bool flag,string query,bool online,bool world=false){
            byte[] data=null;
            if(!online){
                using(var f=new OpenFileDialog{RestoreDirectory=true,Filter="PNG / JPEG|*.png;*.jpg;*.jpeg"}){
                    if(f.ShowDialog(owner)!=DialogResult.OK)return null;
                    if(new FileInfo(f.FileName).Length>16777216)throw new InvalidDataException(Lang.T("Выберите изображение до 16 МБ.","Choose an image up to 16 MB."));
                    data=File.ReadAllBytes(f.FileName);
                }
            }
            using(var form=new MediaPicker(flag,query,data,world)){
                return form.ShowDialog(owner)==DialogResult.OK?form.result:null;
            }
        }
        TrackBar Slider(string caption,int top,int min,int max,int value){
            Theme.Label(this,caption,442,top,142,30,14,true);
            var b=new TrackBar{Minimum=min,Maximum=max,Value=value,TickStyle=TickStyle.None,
                BackColor=Theme.Panel,AutoSize=false,AccessibleName=caption};
            b.SetBounds(575,top,189,29);Controls.Add(b);
            b.ValueChanged+=delegate{use.Enabled=false;timer.Stop();timer.Start();};
            return b;
        }
        internal MediaPicker(bool isFlag,string query,byte[] local,bool news){
            flag=isFlag;world=news;online=local==null;
            Text=flag?Lang.T("Флаг для политического пути","Political path flag"):news?Lang.T("Фото для мировой новости","World news image"):Lang.T("Фото для события","Domestic event image");
            FormBorderStyle=FormBorderStyle.FixedDialog;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterParent;MinimizeBox=MaximizeBox=false;
            BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            int top=online?144:68;
            ClientSize=new Size(788,top+392);
            Theme.Label(this,online?"Wikimedia Commons   /   Public domain, CC0":Text,23,11,740,35,18,true,Theme.Ink);
            if(online){
                terms=Theme.Input(this,query??"",22,50,537,39);terms.MaxLength=100;
                search=Theme.Button(this,Lang.T("Искать","Search"),567,49,197,40,true);
                Theme.Label(this,Lang.T("При поиске фраза выше отправится в Wikimedia Commons. Проверьте изображение и источник. Для вымышленных символов используйте свой файл.",
                    "Search sends the phrase above to Wikimedia Commons. Check the image and source. For fictional symbols, choose your own file."),24,92,735,46,14,false,Theme.Soft);
                search.Click+=delegate{LoadItem(-1);};
                terms.TextChanged+=delegate{Clear();found.Clear();index=-1;credits.Text="";status.Text="";State();};
                terms.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;search.PerformClick();}};
            }
            var frame=new MetalPanel("field");frame.SetBounds(22,top,410,228);Controls.Add(frame);
            view=new PictureBox{BackColor=Theme.Block,SizeMode=PictureBoxSizeMode.Zoom,TabStop=false};
            view.SetBounds(6,6,398,216);frame.Controls.Add(view);
            credits=Theme.Input(this,"",440,top,325,111,true);credits.ReadOnly=true;credits.ScrollBars=ScrollBars.Vertical;
            zoom=Slider(Lang.T("Масштаб","Zoom"),top+121,100,300,100);
            x=Slider(Lang.T("По горизонтали","Horizontal"),top+157,0,100,50);
            y=Slider(Lang.T("По вертикали","Vertical"),top+193,0,100,50);
            back=Theme.Button(this,Lang.T("<   Назад","<   Previous"),22,top+231,199,34);
            next=Theme.Button(this,Lang.T("Далее   >","Next   >"),228,top+231,204,34);
            back.Click+=delegate{LoadItem(index-1);};next.Click+=delegate{LoadItem(index+1);};back.Visible=next.Visible=online;
            string dimensions=flag?"82 x 52   /   41 x 26   /   10 x 7":world?"397 x 153":"210 x 176";
            Theme.Label(this,dimensions,442,top+231,321,33,15,true,Theme.Soft);
            status=Theme.Label(this,"",22,top+267,740,55,14,false,Theme.Gold);
            var reset=Theme.Button(this,Lang.T("Сбросить кадр","Reset crop"),22,top+330,200,40);
            reset.Click+=delegate{if(!busy&&current!=null)Defaults();};
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),431,top+330,136,40);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            use=Theme.Button(this,Lang.T("Использовать","Use image"),575,top+330,190,40,true);
            use.Click+=delegate{if(result!=null&&!timer.Enabled)DialogResult=DialogResult.OK;};
            timer.Tick+=delegate{timer.Stop();Render();};
            if(!online){
                current=local;credits.Text=flag?Lang.T("Флаг впишется в игровой размер целиком. Масштаб можно изменить.","The entire flag fits by default. Zoom in to adjust it."):
                    Lang.T("Сохранится только выбранный фрагмент. Исходное фото останется без изменений.","Only the selected crop is stored. The original file stays unchanged.");
                Render();
            }else State();
        }
        void Clear(){
            timer.Stop();result=null;current=null;
            var old=view.Image;view.Image=null;if(old!=null)old.Dispose();
        }
        void State(){
            if(online){terms.Enabled=!busy;search.Enabled=!busy&&!String.IsNullOrWhiteSpace(terms.Text);}
            back.Enabled=!busy&&index>0;next.Enabled=!busy&&index+1<found.Count;
            x.Enabled=y.Enabled=zoom.Enabled=!busy&&current!=null;
            use.Enabled=!busy&&result!=null&&!timer.Enabled;
        }
        void Defaults(){zoom.Value=100;x.Value=50;y.Value=50;timer.Stop();Render();}
        void Render(){
            if(current==null)return;
            result=null;
            try{
                result=MediaArt.FromBytes(current,flag,world,online?found[index]:null,zoom.Value,x.Value,y.Value);
                var old=view.Image;view.Image=result.Preview(flag);if(old!=null)old.Dispose();
                status.Text=(online?(index+1)+" / "+found.Count+"    ·    ":"")+Lang.T("Проверьте кадр перед сохранением.","Check the crop before saving.");
            }catch(InvalidDataException ex){status.Text=ex.Message;}
            State();
        }
        async void LoadItem(int target){
            if(busy)return;
            busy=true;Clear();State();
            status.Text=Lang.T("Запрашиваем изображения...","Searching for images...");
            try{
                if(target<0){
                    credits.Text="";found.Clear();index=-1;
                    found=await PortraitSearch.Media(terms.Text,flag,stop.Token,null,true);
                    if(IsDisposed||stop.IsCancellationRequested)return;
                    if(found.Count==0){status.Text=Lang.T("Совпадений нет. Сократите запрос или попробуйте название на английском.","No results. Try a shorter phrase or an English name.");return;}
                    target=0;
                }
                index=target;
                var entry=found[index];
                credits.Text=entry.Title+"\r\n"+entry.License+"\r\n"+entry.Artist+"\r\n"+entry.Source;
                current=await PortraitSearch.Photo(entry,stop.Token);
                if(!IsDisposed&&!stop.IsCancellationRequested)Defaults();
            }catch(Exception e){
                if(!IsDisposed&&!stop.IsCancellationRequested)status.Text=e is InvalidDataException?e.Message:Lang.T("Ошибка загрузки. Попробуйте другое фото или свой файл.","Download failed. Try another image or your own file.");
            }finally{if(!IsDisposed&&!stop.IsCancellationRequested){busy=false;State();}}
        }
        protected override void OnFormClosed(FormClosedEventArgs e){stop.Cancel();base.OnFormClosed(e);}
        protected override void Dispose(bool disposing){
            if(disposing&&!IsDisposed){stop.Cancel();stop.Dispose();timer.Dispose();if(view!=null&&view.Image!=null)view.Image.Dispose();}
            base.Dispose(disposing);
        }
    }
}
