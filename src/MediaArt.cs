using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Forge {
    internal partial class Plan {
        public List<PathFlag> Flags=new List<PathFlag>();
    }
    internal sealed class PathFlag {
        public int Path;
        public string Query;
        public MediaArt Art;
    }
    internal static class PathFlags {
        internal static bool SafePath(string path){
            return Regex.IsMatch(path??"",@"\Agfx\\flags\\(?:(?:medium|small)\\)?FF_[A-Z]{3}(?:_path[1-9][0-9]{0,9})?_state\.tga\z");
        }
        internal static void Validate(Plan p){
            if(p.Flags==null)p.Flags=new List<PathFlag>();
            var seen=new HashSet<int>();
            foreach(var item in p.Flags){
                if(item==null||item.Path<1||item.Path>Math.Max(1,p.Paths)||!seen.Add(item.Path))
                    throw new InvalidDataException(Lang.T("Проверьте номера путей для флагов.","Check the flag path numbers."));
                item.Query=Plan.Clean(item.Query,100,true);
                if(item.Art!=null)item.Art.Validate(true);
            }
        }
        internal static bool Has(Plan p,int index){
            return p.Flags!=null&&p.Flags.Any(f=>f.Path==index+1&&f.Art!=null&&f.Art.HasImage);
        }
        internal static string Summary(Plan p){
            if(p==null)return "";
            int flags=p.Flags.Count(f=>f.Art!=null&&f.Art.HasImage);
            int stories=p.Events.Disabled?0:p.Events.Items.Count;
            int news=p.Events.Disabled?0:p.Events.Items.Count(e=>e.World);
            int photos=p.Events.Disabled?0:p.Events.Items.Count(e=>e.Photo!=null&&e.Photo.HasImage);
            if(stories==0&&p.Flags.Count==0)return "";
            return Lang.T("Внутренние события - ","Domestic events - ")+(stories-news)+Lang.T(", мировые новости - ",", world news - ")+news+
                Lang.T(", иллюстрации - ",", pictures - ")+photos+"/"+stories+Lang.T(", флаги - ",", flags - ")+flags+"/"+p.Flags.Count+".";
        }
        internal static void Write(Plan p,string folder){
            foreach(var item in p.Flags){
                if(item.Art==null||!item.Art.HasImage)continue;
                string prefix="FF_"+p.Tag+(p.Paths>0?"_path"+item.Path:"")+"_state.tga";
                foreach(string size in new[]{"","medium","small"}){
                    var relative=Path.Combine(@"gfx\flags",size,prefix);
                    if(!SafePath(relative))throw new InvalidDataException();
                    item.Art.Write(Path.Combine(folder,relative),true);
                }
            }
        }
    }

    // Only opaque, normalised pixels are embedded in projects. Source files and
    // mutable URLs are never required for previewing a saved project or installing.
    internal sealed class MediaArt {
        public string Pixels,Source,License,Artist,Title;
        public bool World;
        [ScriptIgnore] public bool HasImage {get{return !String.IsNullOrEmpty(Pixels);}}
        internal static Size SizeFor(bool flag,bool world){
            return flag?new Size(328,208):world?new Size(397,153):new Size(210,176);
        }
        static InvalidDataException Invalid(){
            return new InvalidDataException(Lang.T("Изображение повреждено или не соответствует размеру. Выберите другой PNG или JPEG.","Invalid image or dimensions. Choose a different PNG or JPEG."));
        }
        byte[] Decode(bool flag){
            Size size=SizeFor(flag,World);
            int n=size.Width*size.Height*4;
            if(!HasImage||Pixels.Length!=((n+2)/3)*4)throw Invalid();
            byte[] data;
            try{data=Convert.FromBase64String(Pixels);}catch(FormatException){throw Invalid();}
            if(data.Length!=n)throw Invalid();
            for(int i=3;i<data.Length;i+=4)if(data[i]!=255)throw Invalid();
            return data;
        }
        public void Validate(bool flag){
            if(HasImage)Decode(flag);
            if(flag&&World)throw Invalid();
            if(Source==null&&Title==null&&Artist==null&&License==null)return;
            PortraitSearch.ValidateCredit(new Leader{Pixels=Pixels,PortraitArtist=Artist,PortraitSource=Source,PortraitLicense=License,PortraitTitle=Title});
        }
        static byte[] Transfer(Bitmap bmp,byte[] pixels=null){
            bool into=pixels!=null;
            int step=bmp.Width*4;
            if(!into)pixels=new byte[step*bmp.Height];
            var bits=bmp.LockBits(new Rectangle(0,0,bmp.Width,bmp.Height),into?ImageLockMode.WriteOnly:ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                for(int y=0;y<bmp.Height;y++){
                    IntPtr row=IntPtr.Add(bits.Scan0,y*bits.Stride);
                    if(into)Marshal.Copy(pixels,step*y,row,step);
                    else Marshal.Copy(row,pixels,step*y,step);
                }
            }finally{bmp.UnlockBits(bits);}
            return pixels;
        }
        public Bitmap Preview(bool flag){
            if(!HasImage)return null;
            byte[] data=Decode(flag);
            Size size=SizeFor(flag,World);
            var bmp=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppArgb);
            try{Transfer(bmp,data);return bmp;}
            catch{bmp.Dispose();throw;}
        }
        static Bitmap Fit(Image source,Size size,bool fitFlag,int zoom,int x,int y){
            float w=source.Width,h=source.Height;
            if(!fitFlag){
                float scale=Math.Min(w/size.Width,h/size.Height);
                w=size.Width*scale;h=size.Height*scale;
            }
            w*=100f/zoom;h*=100f/zoom;
            var bmp=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppArgb);
            try{
                using(var g=Graphics.FromImage(bmp))
                using(var wrap=new ImageAttributes()){
                    g.Clear(fitFlag?Color.White:Color.FromArgb(43,42,38));
                    g.CompositingQuality=CompositingQuality.HighQuality;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(source,new Rectangle(Point.Empty,size),(source.Width-w)*x/100f,(source.Height-h)*y/100f,w,h,GraphicsUnit.Pixel,wrap);
                }
                return bmp;
            }catch{bmp.Dispose();throw;}
        }
        internal static MediaArt FromBytes(byte[] data,bool flag,bool world,PortraitCandidate credit=null,int zoom=100,int x=50,int y=50){
            if(data==null||data.Length<8||data.Length>16777216||zoom<100||zoom>300||x<0||x>100||y<0||y>100)throw Invalid();
            if(!(data[0]==255&&data[1]==216&&data[2]==255)&&!(data[0]==137&&data[1]==80&&data[2]==78&&data[3]==71&&data[4]==13&&data[5]==10&&data[6]==26&&data[7]==10))throw Invalid();
            var art=new MediaArt{World=world&&!flag};
            try{
                using(var stream=new MemoryStream(data,false))
                using(var source=Image.FromStream(stream,false,false)){
                    if((source.RawFormat.Guid!=ImageFormat.Png.Guid&&source.RawFormat.Guid!=ImageFormat.Jpeg.Guid)||
                       source.Width<1||source.Height<1||(long)source.Width*source.Height>64000000L)throw Invalid();
                    using(var bmp=Fit(source,SizeFor(flag,art.World),flag,zoom,x,y)){
                        art.Pixels=Convert.ToBase64String(Transfer(bmp));
                    }
                }
            }catch(ArgumentException){throw Invalid();}catch(ExternalException){throw Invalid();}catch(OutOfMemoryException){throw Invalid();}
            if(credit!=null){art.Source=credit.Source;art.License=credit.License;art.Artist=credit.Artist;art.Title=credit.Title;}
            art.Validate(flag);
            return art;
        }
        public void Write(string path,bool flag,bool world=false){
            Validate(flag);
            if(!HasImage)throw Invalid();
            string folder=Path.GetDirectoryName(Path.GetFullPath(path));
            for(string dir=folder;dir!=null;dir=Path.GetDirectoryName(dir)){
                if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException(Lang.T("Нельзя записывать изображение через ссылку.","Cannot write images through a symbolic link."));
            }
            Directory.CreateDirectory(folder);
            Size size=SizeFor(false,world);
            if(flag){
                string part=Path.GetFileName(folder);
                size=part=="small"?new Size(10,7):part=="medium"?new Size(41,26):new Size(82,52);
            }
            byte[] pixels;
            using(var src=Preview(flag)){
                if(src.Size==size)pixels=Decode(flag);
                else using(var scaled=Fit(src,size,flag,100,50,50))pixels=Transfer(scaled);
            }
            int width=size.Width,height=size.Height;
            using(var w=new BinaryWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
                if(flag){
                    // HOI4 Targa flags are uncompressed BGRA with bottom-left origin.
                    w.Write(new byte[]{0,0,2,0,0,0,0,0,0,0,0,0});
                    w.Write((ushort)width);w.Write((ushort)height);w.Write((byte)32);w.Write((byte)(width==10?0:8));
                    for(int i=height-1;i>=0;i--)w.Write(pixels,i*width*4,width*4);
                }else{
                    w.Write(0x20534444);w.Write(124);w.Write(0x100F);w.Write(height);w.Write(width);w.Write(width*4);
                    for(int i=0;i<13;i++)w.Write(0);
                    w.Write(32);w.Write(0x41);w.Write(0);w.Write(32);
                    w.Write(0x00ff0000);w.Write(0x0000ff00);w.Write(0x000000ff);w.Write(0xff000000u);
                    w.Write(0x1000);for(int i=0;i<4;i++)w.Write(0);
                    w.Write(pixels);
                }
            }
        }
    }
}
