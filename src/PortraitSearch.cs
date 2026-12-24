using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal sealed class PortraitCandidate {
        internal string Title,Source,License,Artist,Thumb;
        internal int Relevance;
        internal byte[] Cached;
        internal void Credit(Leader image){
            image.PortraitTitle=Title;image.PortraitSource=Source;
            image.PortraitLicense=License;image.PortraitArtist=Artist;
            PortraitSearch.ValidateCredit(image);
        }
    }

    // Used only after explicit image search permission. Never include API
    // credentials, the full scenario prompt, project text or user files here.
    internal static partial class PortraitSearch {
        const string Api="https://commons.wikimedia.org/w/api.php";
        const string Page="https://commons.wikimedia.org/?curid=";
        const int MetadataLimit=1024*1024,PhotoLimit=3*1024*1024;
        static readonly Regex UnsafeText=new Regex(@"[\p{Cc}\p{Cf}\p{Cs}<>]",RegexOptions.CultureInvariant);
        static InvalidDataException Bad(){
            return new InvalidDataException(Lang.T("Не удалось прочитать ответ Wikimedia Commons.","Could not read the Wikimedia Commons response."));
        }
        internal static void ValidateCredit(Leader l){
            if(l.PortraitSource==null && l.PortraitArtist==null && l.PortraitLicense==null && l.PortraitTitle==null)return;
            if(!l.HasImage || !Regex.IsMatch(l.PortraitSource??"",@"\Ahttps://commons\.wikimedia\.org/\?curid=[1-9][0-9]{0,15}\z") ||
               (l.PortraitLicense!="Public domain" && l.PortraitLicense!="CC0") ||
               String.IsNullOrWhiteSpace(l.PortraitTitle) || l.PortraitTitle.Length>280 ||
               (l.PortraitArtist??"").Length>180 || UnsafeText.IsMatch(l.PortraitTitle+(l.PortraitArtist??"")))
                throw new InvalidDataException(Lang.T("Некорректные данные об источнике портрета.","Invalid portrait source information."));
        }
        static object Value(Map data,string key){
            object v;
            return data!=null&&data.TryGetValue(key,out v)?v:null;
        }
        static string Plain(string text,int limit){
            if(String.IsNullOrEmpty(text))return "";
            string x=Regex.Replace(text.Substring(0,Math.Min(text.Length,8192)),@"<[^>]{0,1024}>"," ");
            x=WebUtility.HtmlDecode(x);
            x=Regex.Replace(UnsafeText.Replace(x," "),@"\s+"," ").Trim();
            return Lang.Clean(x.Length>limit?x.Substring(0,limit):x);
        }
        static string Metadata(Map data,string key,int limit=100){
            object value=Value(Value(data,key) as Map,"value");
            return Plain(Convert.ToString(value,CultureInfo.InvariantCulture),limit);
        }
        static string License(Map meta){
            if(!String.Equals(Metadata(meta,"Copyrighted"),"false",StringComparison.OrdinalIgnoreCase))return null;
            string attribution=Metadata(meta,"AttributionRequired").ToLowerInvariant();
            if(attribution!=""&&attribution!="false")return null;
            string name=Metadata(meta,"LicenseShortName").ToLowerInvariant();
            string code=Metadata(meta,"License").ToLowerInvariant();
            string link=Metadata(meta,"LicenseUrl",500).ToLowerInvariant();
            if(link!="" && !Regex.IsMatch(link,@"\Ahttps?://creativecommons\.org/publicdomain/(?:zero|mark)/1\.0/?\z"))return null;
            if(name=="public domain"&&(code==""||code=="pd"||code=="public domain"))return "Public domain";
            if((name=="cc0"||name=="cc0 1.0")&&(code==""||code=="cc0"||code=="cc-zero"||code=="pd"))return "CC0";
            return null;
        }
        static bool ValidThumb(string text){
            Uri uri;
            if(String.IsNullOrWhiteSpace(text)||text.Length>2400||!Uri.TryCreate(text,UriKind.Absolute,out uri))return false;
            if(uri.Scheme!=Uri.UriSchemeHttps||(uri.Host!="upload.wikimedia.org"&&uri.Host!="thumb.wikimedia.org")||!uri.IsDefaultPort||
               uri.UserInfo!=""||uri.Query!=""||uri.Fragment!=""||text.IndexOf('\\')>=0)return false;
            return (Regex.IsMatch(text,@"\Ahttps://(?:upload|thumb)\.wikimedia\.org/wikipedia/commons/(?:thumb/)?[a-f0-9]/[a-f0-9]{2}/[^/?#\\\s]+\.(?:jpe?g|png)(?:/[0-9]{2,4}px-[^/?#\\\s]+\.(?:jpe?g|png))?\z",RegexOptions.IgnoreCase)
                ||Regex.IsMatch(text,@"\Ahttps://(?:upload|thumb)\.wikimedia\.org/wikipedia/commons/thumb/[a-f0-9]/[a-f0-9]{2}/[^/?#\\\s]+\.svg/[0-9]{2,4}px-[^/?#\\\s]+\.png\z",RegexOptions.IgnoreCase))
                && !Regex.IsMatch(text,@"%(?:2f|5c|0d|0a|00)",RegexOptions.IgnoreCase);
        }
        static string Query(string name,bool prefix){
            name=Regex.Replace((name??"").Trim(),@"\s+"," ");
            if(name.Length<2||name.Length>60||!Regex.IsMatch(name,@"\A\p{L}[\p{L}\p{M} .'-]+\z"))
                throw new InvalidDataException(Lang.T("Введите только имя исторического лица.","Enter only the historical person's name."));
            string selector=prefix?"&generator=allpages&gapnamespace=6&gaplimit=24&gapprefix="+Uri.EscapeDataString(name+" "):
                "&generator=search&gsrnamespace=6&gsrlimit=16&gsrsearch="+Uri.EscapeDataString("intitle:\""+name+"\" photograph portrait filetype:bitmap");
            return Api+"?action=query&format=json&formatversion=2"+selector+
                "&prop=imageinfo&iiprop=url%7Cmime%7Cextmetadata&iiurlwidth=500&iiextmetadatalanguage=en"+
                "&iiextmetadatafilter=LicenseShortName%7CLicense%7CLicenseUrl%7CCopyrighted%7CAttributionRequired%7CArtist%7CImageDescription%7CCategories";
        }
        static async Task<byte[]> Get(string url,bool photo,CancellationToken cancel,HttpMessageHandler test){
            if(photo?!ValidThumb(url):!url.StartsWith(Api+"?",StringComparison.Ordinal))throw Bad();
            int cap=photo?PhotoLimit:MetadataLimit;
            using(var client=new HttpClient(test??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false},test==null)){
                client.Timeout=TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize=cap;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("FocusForge/0.5.2 (Windows desktop; Wikimedia Commons media picker)");
                using(var reply=await client.GetAsync(url,HttpCompletionOption.ResponseContentRead,cancel).ConfigureAwait(false)){
                    if((int)reply.StatusCode!=200)
                        throw new InvalidDataException("Wikimedia Commons HTTP "+(int)reply.StatusCode+Lang.T(". Повторите позже.",". Try again later."));
                    var header=reply.Content.Headers.ContentType;
                    string kind=header==null?"":header.MediaType.ToLowerInvariant();
                    if(photo?kind!="image/jpeg"&&kind!="image/png":kind!="application/json")throw Bad();
                    byte[] data=await reply.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if(data.Length==0||data.Length>cap)throw Bad();
                    return data;
                }
            }
        }
        static PortraitCandidate Parse(Map page){
            string id=Convert.ToString(Value(page,"pageid"),CultureInfo.InvariantCulture);
            if(!Regex.IsMatch(id,@"\A[1-9][0-9]{0,15}\z"))return null;
            string title=Plain(Value(page,"title") as string,280);
            if(!Regex.IsMatch(title,@"\AFile:.+\.(?:png|jpe?g)\z",RegexOptions.IgnoreCase))return null;
            var array=Value(page,"imageinfo") as object[];
            if(array==null||array.Length!=1)return null;
            var image=array[0] as Map;
            object width=Value(image,"thumbwidth"),height=Value(image,"thumbheight");
            if(width is int&&height is int&&((int)width>(int)height*1.08||(int)width<110||(int)height<130))return null;
            string type=Value(image,"mime") as string;
            if(type!="image/jpeg"&&type!="image/png")return null;
            string thumb=Value(image,"thumburl") as string;
            // Keep only the thumbnail location, discarding Commons campaign tracking.
            if(thumb!=null)thumb=Regex.Replace(thumb,@"\?utm_source=commons\.wikimedia\.org&utm_campaign=imageinfo&utm_content=thumbnail(?:_unscaled)?\z","");
            var metadata=Value(image,"extmetadata") as Map;
            string license=License(metadata);
            if(license==null||!ValidThumb(thumb))return null;
            // Keep photographic material. A text match on a portrait painting
            // or fan illustration is insufficient to identify a real photograph.
            string info=title+" "+Metadata(metadata,"ImageDescription",900)+" "+Metadata(metadata,"Categories",3000);
            if(!Regex.IsMatch(info,@"photograph|photo |foto|фотогра|фото |daguerreotype|negative[s]?\b",RegexOptions.IgnoreCase)||
                Regex.IsMatch(info,@"engraved portrait|engraving of|fan ?art|cosplay|fictional character|video game|anime\b|漫画|manga\b|illustration|cartoon|comic book|nude |nudity|naked |эротик|обнаж",RegexOptions.IgnoreCase))return null;
            return new PortraitCandidate{Title=title,License=license,Source=Page+id,Artist=Metadata(metadata,"Artist",180),Thumb=thumb};
        }
        internal static async Task<List<PortraitCandidate>> Search(string name,CancellationToken cancel,HttpMessageHandler test=null){
            return await Lookup(name,false,cancel,test).ConfigureAwait(false);
        }
        static async Task<List<PortraitCandidate>> Lookup(string name,bool prefix,CancellationToken cancel,HttpMessageHandler test){
            byte[] data=await Get(Query(name,prefix),false,cancel,test).ConfigureAwait(false);
            Map root;
            try{root=Plan.Json().DeserializeObject(Encoding.UTF8.GetString(data)) as Map;}
            catch(ArgumentException){throw Bad();}
            catch(InvalidOperationException){throw Bad();}
            if(root==null)throw Bad();
            var error=Value(root,"error") as Map;
            if(error!=null){
                if((Value(error,"code") as string)=="cirrussearch-too-busy-error"){
                    if(!prefix)return await Lookup(name,true,cancel,test).ConfigureAwait(false);
                    throw new InvalidDataException(Lang.T("Поиск Wikimedia Commons перегружен. Попробуйте позже или выберите свой файл.","Wikimedia Commons search is busy. Try again later or choose a local file."));
                }
                throw Bad();
            }
            var results=new List<PortraitCandidate>();
            var pages=Value(Value(root,"query") as Map,"pages") as object[];
            if(pages==null)return results;
            foreach(object raw in pages.Take(prefix?24:16)){
                var candidate=Parse(raw as Map);
                if(candidate!=null && !results.Any(x=>x.Source==candidate.Source))results.Add(candidate);
            }
            return results.OrderByDescending(c=>Regex.IsMatch(c.Title,@"portrait|head and shoulders|портрет",RegexOptions.IgnoreCase)).ThenBy(c=>c.Title.Length).ToList();
        }
        static void CheckDimensions(byte[] data){
            // Check the header before handing external image bytes to GDI+.
            long w=0,h=0;
            if(data.Length>=24 && data[0]==137 && data[1]==80 && data[2]==78 && data[3]==71){
                for(int i=0;i<4;i++){w=w*256+data[16+i];h=h*256+data[20+i];}
            }else if(data.Length>=12 && data[0]==255 && data[1]==216){
                int pos=2;
                while(pos+9<data.Length && data[pos]==255){
                    int kind=data[pos+1],length=256*data[pos+2]+data[pos+3];
                    if(length<2||pos+2+length>data.Length)break;
                    if(kind==192||kind==193||kind==194){
                        h=256*data[pos+5]+data[pos+6];w=256*data[pos+7]+data[pos+8];break;
                    }
                    pos+=length+2;
                }
            }
            if(w<1||h<1||w>4096||h>4096||w*h>4000000L)throw Bad();
        }
        internal static async Task<byte[]> Photo(PortraitCandidate candidate,CancellationToken cancel,HttpMessageHandler test=null){
            if(candidate.Cached!=null)return candidate.Cached;
            byte[] data=await Get(candidate.Thumb,true,cancel,test).ConfigureAwait(false);
            CheckDimensions(data);
            candidate.Cached=data;
            return data;
        }
    }

    internal sealed class PortraitSearchDialog:PaintedDialog {
        readonly TextBox query,details,source;
        readonly Label status;
        readonly CheckBox confirm;
        readonly Button search,previous,next,use;
        readonly PictureBox preview;
        readonly TrackBar zoom,x,y;
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly System.Windows.Forms.Timer update=new System.Windows.Forms.Timer{Interval=120};
        readonly bool remote;
        List<PortraitCandidate> photos=new List<PortraitCandidate>();
        int index=-1;
        bool busy;
        byte[] current;
        public Leader Result{get;private set;}
        internal PortraitSearchDialog(string name):this(name,null){}
        internal PortraitSearchDialog(byte[] image):this("",image){}
        TrackBar Slider(string caption,int top,int min,int max,int value){
            Theme.Label(this,caption,217,top,160,29,14,true);
            var slider=new TrackBar{Minimum=min,Maximum=max,Value=value,TickStyle=TickStyle.None,
                BackColor=Theme.Panel,AutoSize=false,AccessibleName=caption};
            slider.SetBounds(374,top,311,29);Controls.Add(slider);
            slider.ValueChanged+=delegate{use.Enabled=false;update.Stop();update.Start();};
            return slider;
        }
        PortraitSearchDialog(string name,byte[] image){
            remote=image==null;
            Text=remote?Lang.T("Фото из Wikimedia Commons","Photo from Wikimedia Commons"):Lang.T("Кадрирование портрета","Crop portrait");
            FormBorderStyle=FormBorderStyle.FixedDialog;AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.CenterParent;MinimizeBox=MaximizeBox=false;
            BackColor=Theme.Panel;ForeColor=Theme.Ink;Font=Theme.F(14);
            int top=remote?158:55;
            ClientSize=new Size(706,top+384);
            if(remote){
                Theme.Label(this,Lang.T("Поиск фотографий исторических лиц","Find a historical photograph"),21,9,665,31,17,true);
                query=Theme.Input(this,name,22,44,478,37);query.MaxLength=60;
                query.AccessibleName=Lang.T("Имя для поиска","Search name");
                search=Theme.Button(this,Lang.T("Искать фото","Search photos"),508,42,177,40,true);
                confirm=new CheckBox{Text=Lang.T("Ищу реального исторического деятеля. Отправить это имя в Wikimedia Commons.",
                    "I am looking for a real historical figure. Send this name to Wikimedia Commons."),
                    BackColor=Color.Transparent,ForeColor=Theme.Ink,Font=Theme.F(14),UseMnemonic=false};
                confirm.SetBounds(25,84,659,26);Controls.Add(confirm);
                Theme.Label(this,Lang.T("Только Public Domain и CC0. Для вымышленных персонажей выберите свой файл. Проверьте личность и источник перед сохранением.",
                    "Public domain and CC0 only. For fictional characters, choose your own file. Verify the person and source before saving."),22,111,659,42,13,false,Theme.Soft);
                search.Click+=delegate{LoadPhoto(-1);};
                query.TextChanged+=delegate{confirm.Checked=false;};
                confirm.CheckedChanged+=delegate{ResetResults();};
            }else Theme.Label(this,Lang.T("Выберите фрагмент для игрового портрета","Frame the in-game portrait"),22,10,662,32,17,true);
            var frame=new MetalPanel("field");frame.SetBounds(22,top,172,226);Controls.Add(frame);
            preview=new PictureBox{BackColor=Theme.Block,SizeMode=PictureBoxSizeMode.Zoom,TabStop=false,
                AccessibleName=Lang.T("Игровой портрет","In-game portrait")};
            preview.SetBounds(8,8,156,210);frame.Controls.Add(preview);
            details=Theme.Input(this,"",217,top,468,94,true);details.ReadOnly=true;details.ScrollBars=ScrollBars.Vertical;
            details.AccessibleName=Lang.T("Фото, лицензия и автор","Photo, license and artist");
            source=Theme.Input(this,"",217,top+99,468,34);source.ReadOnly=true;source.Visible=remote;
            source.AccessibleName=Lang.T("Ссылка на источник","Source link");
            if(!remote)Theme.Label(this,"PNG / JPEG      ·      156 x 210",218,top+99,465,34,14,true,Theme.Soft);
            zoom=Slider(Lang.T("Масштаб","Zoom"),top+142,100,300,100);
            x=Slider(Lang.T("По горизонтали","Horizontal"),top+178,0,100,50);
            y=Slider(Lang.T("По вертикали","Vertical"),top+214,0,100,12);
            previous=Theme.Button(this,"<",22,top+232,81,35);next=Theme.Button(this,">",113,top+232,81,35);
            previous.AccessibleName=Lang.T("Предыдущее фото","Previous photo");next.AccessibleName=Lang.T("Следующее фото","Next photo");
            previous.Visible=next.Visible=remote;
            previous.Click+=delegate{LoadPhoto(index-1);};next.Click+=delegate{LoadPhoto(index+1);};
            status=Theme.Label(this,"",22,top+272,663,46,14,false,Theme.Gold);
            var reset=Theme.Button(this,Lang.T("Сбросить кадр","Reset crop"),22,top+327,172,39);
            reset.Click+=delegate{Defaults();};
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),351,top+327,128,39);
            cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            use=Theme.Button(this,Lang.T("Использовать","Use portrait"),487,top+327,198,39,true);
            use.Click+=delegate{if(Result!=null)DialogResult=DialogResult.OK;};
            update.Tick+=delegate{update.Stop();Render();};
            if(remote)ResetResults();
            else{
                current=image;
                details.Text=Lang.T("Локальный файл. Измените масштаб и положение портрета ползунками. В проект сохранится только выбранный фрагмент.",
                    "Local file. Adjust the zoom and position with the sliders. Only the selected crop is saved in the project.");
                Render();
            }
        }
        void Defaults(){zoom.Value=100;x.Value=50;y.Value=12;update.Stop();Render();}
        void ControlsState(){
            if(remote){
                query.Enabled=confirm.Enabled=!busy;
                search.Enabled=!busy&&confirm.Checked;
                previous.Enabled=!busy&&index>0;next.Enabled=!busy&&index+1<photos.Count;
            }
            use.Enabled=!busy&&Result!=null&&!update.Enabled;
            zoom.Enabled=x.Enabled=y.Enabled=current!=null&&!busy;
        }
        void ClearPreview(){
            update.Stop();Result=null;
            if(preview.Image!=null){var prior=preview.Image;preview.Image=null;prior.Dispose();}
        }
        void ResetResults(){
            photos.Clear();index=-1;current=null;
            ClearPreview();details.Text=source.Text=status.Text="";ControlsState();
        }
        void Render(){
            ClearPreview();
            if(current!=null){
                try{
                    var image=new Leader();
                    image.SetPortrait(current,x.Value,y.Value,zoom.Value);
                    if(remote)photos[index].Credit(image);
                    preview.Image=image.Preview();Result=image;
                    status.Text=(remote?(index+1)+" / "+photos.Count+"    ·    ":"")+
                        Lang.T("В проекте сохранится портрет размером 156 x 210.","The project will store a 156 x 210 portrait.");
                }catch(InvalidDataException ex){status.Text=ex.Message;}
            }
            ControlsState();
        }
        async void LoadPhoto(int target){
            if(busy||!confirm.Checked)return;
            if(target<0)ResetResults();
            busy=true;current=null;ClearPreview();ControlsState();
            status.Text=Lang.T("Загружаем данные из Wikimedia Commons...","Loading from Wikimedia Commons...");
            try{
                if(target<0){
                    var found=await PortraitSearch.Search(query.Text,stop.Token);
                    if(IsDisposed||stop.IsCancellationRequested)return;
                    photos=found;
                    if(photos.Count==0){
                        status.Text=Lang.T("Подходящих фото нет. Попробуйте имя на другом языке или выберите свой файл.",
                            "No matching photos. Try the name in another language or choose your own file.");
                        return;
                    }
                    target=0;
                }
                index=target;
                var entry=photos[index];
                details.Text=entry.Title+Environment.NewLine+entry.License+Environment.NewLine+
                    (String.IsNullOrEmpty(entry.Artist)?Lang.T("Автор не указан","Artist not listed"):entry.Artist);
                source.Text=entry.Source;
                var data=await PortraitSearch.Photo(entry,stop.Token);
                if(IsDisposed||stop.IsCancellationRequested)return;
                current=data;Defaults();
            }catch(Exception ex){
                if(!IsDisposed&&!stop.IsCancellationRequested)
                    status.Text=ex is InvalidDataException?ex.Message:Lang.T("Не удалось получить фото. Проверьте соединение или выберите другой файл.",
                        "Could not load the photo. Check your connection or try a different file.");
            }finally{
                if(!IsDisposed&&!stop.IsCancellationRequested){busy=false;ControlsState();}
            }
        }
        protected override void OnFormClosed(FormClosedEventArgs e){stop.Cancel();base.OnFormClosed(e);}
        protected override void Dispose(bool disposing){
            if(disposing&&!IsDisposed){
                stop.Cancel();stop.Dispose();update.Stop();update.Dispose();
                if(preview!=null && preview.Image!=null){var old=preview.Image;preview.Image=null;old.Dispose();}
            }
            base.Dispose(disposing);
        }
    }
}
