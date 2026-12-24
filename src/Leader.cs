using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace Forge {
    internal sealed class Leader {
        public string Name,Bio,Appearance,Pixels;
        public string PortraitSource,PortraitLicense,PortraitArtist,PortraitTitle;
        public bool Female;
        const int W=156,H=210,Pitch=W*4,Length=Pitch*H;
        public const string CharacterFile=@"common\characters\ff_leader_character.txt";
        public static readonly string[] ArtFiles={
            @"gfx\leaders\FocusForge\ff_leader.dds",
            @"interface\ff_leader.gfx"
        };
        [ScriptIgnore]
        public bool HasImage {get{return !String.IsNullOrEmpty(Pixels);}}

        static InvalidDataException BadPixels(){
            return new InvalidDataException(Lang.T("Повреждены данные портрета в проекте.","The portrait data in this project is damaged."));
        }
        byte[] Decode(){
            if(!HasImage||Pixels.Length!=((Length+2)/3)*4)throw BadPixels();
            byte[] data;
            try{data=Convert.FromBase64String(Pixels);}
            catch(FormatException){throw BadPixels();}
            if(data.Length!=Length)throw BadPixels();
            for(int i=3;i<data.Length;i+=4)if(data[i]!=255)throw BadPixels();
            return data;
        }
        public void Validate(){
            Name=Plan.Clean(Name,60);
            Bio=Plan.Clean(Bio,400);
            Appearance=Plan.Clean(Appearance,300,true);
            if(HasImage)Decode();
            PortraitSearch.ValidateCredit(this);
        }
        // Raw project bytes and the uncompressed DDS use the same top-down BGRA order.
        static void Transfer(Bitmap bmp,byte[] buf,bool intoBitmap){
            var bits=bmp.LockBits(new Rectangle(0,0,W,H),intoBitmap?ImageLockMode.WriteOnly:ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{
                for(int y=0;y<H;y++){
                    IntPtr row=IntPtr.Add(bits.Scan0,bits.Stride*y);
                    if(intoBitmap)Marshal.Copy(buf,Pitch*y,row,Pitch);
                    else Marshal.Copy(row,buf,Pitch*y,Pitch);
                }
            }finally{bmp.UnlockBits(bits);}
        }
        public Bitmap Preview(){
            if(!HasImage)return null;
            byte[] data=Decode();
            var bmp=new Bitmap(W,H,PixelFormat.Format32bppArgb);
            try{Transfer(bmp,data,true);return bmp;}
            catch{bmp.Dispose();throw;}
        }
        public void CopyArt(Leader source){
            Pixels=source==null?null:source.Pixels;
            PortraitSource=source==null?null:source.PortraitSource;
            PortraitLicense=source==null?null:source.PortraitLicense;
            PortraitArtist=source==null?null:source.PortraitArtist;
            PortraitTitle=source==null?null:source.PortraitTitle;
        }
        // Keep the original centered framing for existing generated images.
        public void SetImage(byte[] encoded){SetPortrait(encoded,50,50);}
        public void SetPortrait(byte[] encoded,int horizontal=50,int vertical=12,int zoom=100){
            if(horizontal<0||horizontal>100||vertical<0||vertical>100||zoom<100||zoom>300)
                throw new InvalidDataException(Lang.T("Проверьте положение портрета.","Check the portrait position."));
            if(encoded==null || encoded.Length<8 || !(
                (encoded[0]==0xff&&encoded[1]==0xd8&&encoded[2]==0xff)||
                (encoded[0]==137&&encoded[1]==80&&encoded[2]==78&&encoded[3]==71&&
                 encoded[4]==13&&encoded[5]==10&&encoded[6]==26&&encoded[7]==10)))
                throw new InvalidDataException(Lang.T("Портрет должен быть изображением PNG или JPEG.","Choose a PNG or JPEG file for the portrait."));
            var raw=new byte[Length];
            try{
                using(var stream=new MemoryStream(encoded,false))
                using(var original=Image.FromStream(stream,false,false)){
                    if(original.RawFormat.Guid!=ImageFormat.Png.Guid&&original.RawFormat.Guid!=ImageFormat.Jpeg.Guid)
                        throw new InvalidDataException(Lang.T("Поддерживаются только PNG и JPEG.","Only PNG and JPEG files are supported."));
                    if(original.Width<=0 || original.Height<=0 || (long)original.Width*original.Height>64000000L)
                        throw new InvalidDataException(Lang.T("Слишком большой портрет. Выберите изображение до 64 мегапикселей.","The portrait is too large. Choose an image of up to 64 megapixels."));
                    float scale=Math.Min(original.Width/(float)W,original.Height/(float)H)*(100f/zoom);
                    float sw=W*scale,sh=H*scale;
                    using(var bmp=new Bitmap(W,H,PixelFormat.Format32bppArgb)){
                        using(var g=Graphics.FromImage(bmp))
                        using(var wrap=new ImageAttributes()){
                            g.Clear(Color.FromArgb(43,48,47));
                            g.CompositingMode=CompositingMode.SourceOver;
                            g.CompositingQuality=CompositingQuality.HighQuality;
                            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode=PixelOffsetMode.Half;
                            wrap.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(original,new Rectangle(0,0,W,H),
                                (original.Width-sw)*(horizontal/100f),(original.Height-sh)*(vertical/100f),sw,sh,GraphicsUnit.Pixel,wrap);
                        }
                        Transfer(bmp,raw,false);
                    }
                }
            }catch(ArgumentException ex){throw new InvalidDataException(Lang.T("Не удалось прочитать изображение портрета.","Could not read the portrait image."),ex);}
             catch(ExternalException ex){throw new InvalidDataException(Lang.T("Не удалось обработать портрет.","Could not process the portrait."),ex);}
             catch(OutOfMemoryException ex){throw new InvalidDataException(Lang.T("Портрет повреждён или слишком велик для обработки.","The portrait is damaged or too large to process."),ex);}
            for(int i=3;i<raw.Length;i+=4)raw[i]=255;
            Pixels=Convert.ToBase64String(raw);
            PortraitSource=PortraitLicense=PortraitArtist=PortraitTitle=null;
        }
        static string Destination(string folder,string relative){
            string path=Path.Combine(Path.GetFullPath(folder),relative);
            for(string p=path;p!=null;p=Path.GetDirectoryName(p)){
                try{
                    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                        throw new IOException(Lang.T("Нельзя записать портрет через ссылку или соединение папок.","Cannot write a portrait through a symbolic link or junction."));
                }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            }
            if(File.Exists(path)||Directory.Exists(path))throw new IOException(Lang.T("Файлы портрета уже существуют.","The portrait files already exist."));
            return path;
        }
        public static string Sprite(int index){return "GFX_FF_generated_leader"+(index==1?"":"_"+index);}
        public static string Portrait(int index){return index==1?ArtFiles[0]:@"gfx\leaders\FocusForge\ff_leader_"+index+".dds";}
        public void Export(string folder){if(HasImage)ExportAll(folder,new[]{this});}
        void WriteDds(string folder,int index){
            byte[] data=Decode();
            var dds=Destination(folder,Portrait(index));
            Directory.CreateDirectory(Path.GetDirectoryName(dds));
            using(var w=new BinaryWriter(new FileStream(dds,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
                w.Write(0x20534444); // DDS magic
                w.Write(124); w.Write(0x100F); // CAPS, HEIGHT, WIDTH, PITCH, PIXELFORMAT
                w.Write(H); w.Write(W); w.Write(Pitch);
                w.Write(0);w.Write(0); // no depth, no mipmap chain
                for(int i=0;i<11;i++)w.Write(0);
                w.Write(32);w.Write(0x41);w.Write(0);w.Write(32); // DDPF_RGB | DDPF_ALPHAPIXELS
                w.Write(0x00ff0000);w.Write(0x0000ff00);w.Write(0x000000ff);w.Write(0xff000000u);
                w.Write(0x1000); // DDSCAPS_TEXTURE
                for(int i=0;i<4;i++)w.Write(0);
                w.Write(data);
            }
        }
        internal static void ExportAll(string folder,System.Collections.Generic.IList<Leader> images){
            if(images.Count==0)return;
            var gfx=Destination(folder,ArtFiles[1]);
            for(int i=1;i<=images.Count;i++)Destination(folder,Portrait(i));
            Directory.CreateDirectory(Path.GetDirectoryName(gfx));
            using(var w=new StreamWriter(new FileStream(gfx,FileMode.CreateNew,FileAccess.Write,FileShare.None),new UTF8Encoding(false))){
                w.WriteLine("spriteTypes = {");
                for(int i=1;i<=images.Count;i++){
                    images[i-1].WriteDds(folder,i);
                    w.WriteLine("    spriteType = {");
                    w.WriteLine("        name = \""+Sprite(i)+"\"");
                    w.WriteLine("        texturefile = \""+Portrait(i).Replace('\\','/')+"\"");
                    w.WriteLine("    }");
                }
                w.WriteLine("}");
            }
        }
    }
}
