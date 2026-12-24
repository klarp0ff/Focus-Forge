using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;

namespace Forge {
    internal static class LeaderTests {
        static int checks;
        static void Check(bool success,string label){
            if(!success)throw new Exception("Leader tests: "+label);
            checks++;
        }
        static void Reject<T>(Action act,string label) where T:Exception{
            try{act();}catch(T){checks++;return;}
            throw new Exception("Expected rejection: "+label);
        }
        static Leader NewLeader(){
            return new Leader{Name="Вера Заречная",Bio="Делегат от союза речников.",Appearance="Серый жакет"};
        }
        // All test images are synthetic colour fields. None are loaded from disk.
        static byte[] Sample(ImageFormat format,bool wide,bool transparent=false){
            using(var bmp=new Bitmap(wide?600:180,wide?240:640,PixelFormat.Format32bppArgb))
            using(var ms=new MemoryStream()){
                using(var g=Graphics.FromImage(bmp)){
                    g.Clear(transparent?Color.Transparent:Color.Blue);
                    if(!transparent){
                        g.FillRectangle(Brushes.Red,wide?180:0,wide?0:180,wide?240:180,wide?240:280);
                        g.FillRectangle(Brushes.Green,wide?180:0,wide?120:320,wide?240:180,wide?120:140);
                    }
                }
                bmp.Save(ms,format);
                return ms.ToArray();
            }
        }
        static void VerifyPreview(Leader leader){
            using(var img=leader.Preview()){
                Check(img.Width==156 && img.Height==210,"preview dimensions");
                var top=img.GetPixel(6,6);
                var bottom=img.GetPixel(150,200);
                Check(top.R>220&&top.B<25&&top.A==255,"centered and upright top");
                Check(bottom.G>105&&bottom.B<30&&bottom.R<30&&bottom.A==255,"centered and upright bottom");
            }
        }
        static void VerifyDds(string file,Leader leader){
            byte[] data=File.ReadAllBytes(file);
            Check(data.Length==128+156*210*4&&Encoding.ASCII.GetString(data,0,4)=="DDS ","DDS header + payload");
            Func<int,uint> value=i=>BitConverter.ToUInt32(data,i);
            Check(value(4)==124&&value(8)==0x100f&&value(12)==210&&value(16)==156&&value(20)==624,"DDS dimensions and pitch");
            Check(value(76)==32&&value(80)==0x41&&value(84)==0&&value(88)==32&&value(108)==0x1000,"uncompressed RGB + alpha");
            Check(value(92)==0xff0000&&value(96)==0xff00&&value(100)==0xff&&value(104)==0xff000000,"BGRA masks");
            Check(data.Skip(128).SequenceEqual(Convert.FromBase64String(leader.Pixels)),"no changes to project pixel bytes");
            Check(data[128]==0&&data[129]==0&&data[130]==255&&data[131]==255,"first pixel B G R A");
        }
        static Leader ImageTests(){
            var l=NewLeader();
            Check(!l.HasImage&&l.Preview()==null,"leader without portrait");
            l.Validate();
            l.SetImage(Sample(ImageFormat.Jpeg,false));
            VerifyPreview(l);
            l.SetImage(Sample(ImageFormat.Png,true,true));
            var opaque=Convert.FromBase64String(l.Pixels);
            Check(opaque.Where((x,i)=>i%4==3).All(a=>a==255),"flattened alpha");
            l.SetImage(Sample(ImageFormat.Png,true));
            VerifyPreview(l);
            l.Validate();
            string prior=l.Pixels;
            Reject<InvalidDataException>(()=>l.SetImage(null),"null image");
            Reject<InvalidDataException>(()=>l.SetImage(Sample(ImageFormat.Bmp,false)),"wrong format");
            Reject<InvalidDataException>(()=>l.SetImage(new byte[]{137,80,78,71,13,10,26,10,0}),"broken PNG");
            Check(l.Pixels==prior,"rejected import keeps prior image");
            var serialized=Plan.Json().Serialize(l);
            Check(!serialized.Contains("HasImage")&&!serialized.Contains("ArtFiles"),"project only stores fields");
            var clone=Plan.Json().Deserialize<Leader>(serialized);
            clone.Validate();VerifyPreview(clone);
            foreach(var bad in new Action<Leader>[]{
                x=>x.Name=" ",x=>x.Name=new string('x',61),x=>x.Bio=new string('x',401),
                x=>x.Appearance=new string('x',301),x=>x.Appearance="unsafe #",x=>x.Bio="[script]",
                x=>x.Pixels="QQ==",x=>x.Pixels=new string('!',prior.Length),
                x=>{var data=Convert.FromBase64String(prior);data[3]=0;x.Pixels=Convert.ToBase64String(data);}
            }){
                var invalid=NewLeader();bad(invalid);Reject<InvalidDataException>(invalid.Validate,"unsafe project");
            }
            return clone;
        }
        static void VerifyDirectory(DirectoryInfo dir){
            for(var d=dir;d!=null;d=d.Parent)
                Check(d.Exists && (d.Attributes&FileAttributes.ReparsePoint)==0,"test folder must not traverse a link");
        }
        public static void Run(){
            var work=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            Check(work.Name=="work","test executable must reside under work");
            VerifyDirectory(work);
            var spool=Directory.CreateDirectory(Path.Combine(work.FullName,"run-"+Guid.NewGuid().ToString("N")));
            Run(spool.FullName);
        }
        public static void Run(string spool){
            checks=0;
            var temp=new DirectoryInfo(Path.GetFullPath(spool));
            Check(temp.Exists&&temp.Parent!=null&&temp.Parent.Name=="work","isolated test spool");
            VerifyDirectory(temp);
            string root=Path.Combine(temp.FullName,"portrait-"+Guid.NewGuid().ToString("N"));
            Check(!Directory.Exists(root)&&!File.Exists(root),"fresh temporary mod");
            Directory.CreateDirectory(root);
            string desc=Path.Combine(root,"descriptor.mod");
            string descriptor="version=\"1\"\nname=\""+Install.Name+"\"\n";
            File.WriteAllText(desc,descriptor);
            var leader=ImageTests();
            string actor=Path.Combine(root,Leader.CharacterFile);
            var art=Leader.ArtFiles.Select(x=>Path.Combine(root,x)).ToArray();
            var owned=Install.Owned.Select(x=>Path.Combine(root,x)).ToArray();
            var plain=Demo.Soviet();
            var with=Demo.Soviet();
            with.Chief=leader;
            var noArt=Demo.Soviet();
            noArt.Chief=NewLeader();
            Install.Commit(root,plain);
            Check(!art.Any(File.Exists),"no art in a plain project");
            Install.Commit(root,with);
            VerifyDds(art[0],leader);
            var refData=File.ReadAllBytes(art[0]);
            var gfx=File.ReadAllText(art[1]);
            Check(gfx.Contains("GFX_FF_generated_leader")&&gfx.Contains("gfx/leaders/FocusForge/ff_leader.dds"),"sprite definition");
            Check(File.ReadAllText(actor).Contains("GFX_FF_generated_leader")&&File.ReadAllText(owned[0]).Contains("promote_leader = yes")&&File.ReadAllText(owned[1]).Contains(leader.Name),"script and localisation");
            VerifyPreview(Plan.Load(owned[3]).Chief);
            Reject<IOException>(()=>leader.Export(root),"direct overwrite");
            var unrelated=Path.Combine(Path.GetDirectoryName(art[0]),"unrelated.txt");
            File.WriteAllText(unrelated,"keep");
            File.AppendAllText(art[1],"# local edit");
            Reject<IOException>(()=>Install.Commit(root,plain),"manual change blocks switching");
            Reject<IOException>(()=>Install.RestoreAt(root),"manual change blocks restore");
            Check(File.ReadAllText(art[1]).EndsWith("# local edit"),"manual image change kept");
            File.WriteAllText(art[1],gfx,new UTF8Encoding(false));
            using(var held=File.Open(owned[0],FileMode.Open,FileAccess.Read,FileShare.Read)){
                Reject<IOException>(()=>Install.Commit(root,plain),"locked tree blocks replacement");
            }
            Check(File.ReadAllBytes(art[0]).SequenceEqual(refData)&&File.ReadAllText(art[1])==gfx,"art rollback on failed replacement");
            Install.Commit(root,noArt);
            Check(!art.Any(File.Exists)&&File.ReadAllText(actor).Contains("GFX_portrait_unknown"),"text-only leader switch");
            Install.Commit(root,with);
            Install.Commit(root,plain);
            Check(!art.Any(File.Exists)&&!File.Exists(actor),"portrait removal");
            Install.Commit(root,with);
            using(var held=File.Open(art[1],FileMode.Open,FileAccess.Read,FileShare.Read)){
                Reject<IOException>(()=>Install.RestoreAt(root),"locked sprite blocks restore");
            }
            Check(art.Concat(owned).All(File.Exists)&&File.ReadAllBytes(art[0]).SequenceEqual(refData),"restore rollback");
            int expectedCount=File.Exists(Path.Combine(root,BookmarkFile.Relative))?9:8;
            string archived=Install.RestoreAt(root);
            string history=Path.GetDirectoryName(archived);
            Check(!art.Concat(owned).Any(File.Exists)&&!File.Exists(actor)&&Directory.GetFiles(history).Length==expectedCount,"leader and all project files archived");
            Check(art.All(x=>File.Exists(Path.Combine(history,Path.GetFileName(x)+".bak"))),"images backed up");
            var reload=Plan.Load(archived);
            VerifyPreview(reload.Chief);
            Install.Commit(root,reload);
            Check(File.ReadAllBytes(art[0]).SequenceEqual(refData)&&File.ReadAllText(art[1])==gfx,"portrait roundtrip");
            Install.Commit(root,plain);
            Check(!art.Any(File.Exists)&&File.ReadAllText(unrelated)=="keep"&&File.ReadAllText(desc)==descriptor,"other files preserved");
            Console.WriteLine("Passed "+checks+" leader portrait and surrogate install/restore checks.");
        }
    }
}
