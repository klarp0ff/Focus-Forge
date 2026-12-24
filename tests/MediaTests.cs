using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
namespace Forge {
    internal static class MediaTests {
        static void Check(bool ok,string label){if(!ok)throw new Exception("0.5 media "+label);}
        static void Reject(Action action){try{action();}catch(InvalidDataException){return;}catch(IOException){return;}throw new Exception("Invalid media accepted");}
        static byte[] Sample(){
            using(var bmp=new Bitmap(500,350))
            using(var ms=new MemoryStream()){
                using(var g=Graphics.FromImage(bmp)){g.Clear(Color.DarkBlue);g.FillRectangle(Brushes.Red,0,0,500,165);}
                bmp.Save(ms,ImageFormat.Png);return ms.ToArray();
            }
        }
        sealed class Mock:HttpMessageHandler {
            public int Calls;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
                Check(req.Method==HttpMethod.Get&&req.Headers.Authorization==null&&req.Content==null,"network privacy");
                Calls++;
                string kind;
                byte[] data;
                if(req.RequestUri.Host=="commons.wikimedia.org"){
                    bool flag=req.RequestUri.Query.Contains("titles=");
                    string name=flag?"Flag of Austria.svg":"Docks 1936.jpg";
                    string url="https://thumb.wikimedia.org/wikipedia/commons/thumb/a/a1/"+name.Replace(" ","_")+"/960px-"+name.Replace(" ","_")+(flag?".png":"")+"?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail";
                    var meta=new {LicenseShortName=new{value="Public domain"},Copyrighted=new{value="False"},License=new{value="pd"},ImageDescription=new{value=flag?"Flag of Austria":"An old photograph of the docks."}};
                    var ok=new{pageid=flag?11:12,title="File:"+name,imageinfo=new[]{new{mime=flag?"image/svg+xml":"image/jpeg",thumburl=url,extmetadata=meta}}};
                    var bad=new{pageid=9,title="File:"+name,imageinfo=new[]{new{mime="image/png",thumburl=url.Replace("thumb.wikimedia.org","other.invalid"),extmetadata=meta}}};
                    data=Encoding.UTF8.GetBytes(Plan.Json().Serialize(new{query=new{pages=new[]{bad,ok}}}));kind="application/json";
                }else{
                    Check(req.RequestUri.Host=="thumb.wikimedia.org"&&req.RequestUri.Query=="","strict media URL");
                    data=Sample();kind="image/png";
                }
                var answer=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(data)};
                answer.Content.Headers.ContentType=new MediaTypeHeaderValue(kind);
                return Task.FromResult(answer);
            }
        }
        static void Tga(string file,int x,int y){
            var b=File.ReadAllBytes(file);
            Check(b.Length==18+4*x*y&&b[2]==2&&b[12]==x&&b[14]==y&&b[16]==32,"TGA header");
            Check(b[18]>100&&b[20]<20&&b[b.Length-2]>220&&b[b.Length-4]<20,"bottom row first");
        }
        public static void Run(string spool){
            var p=ExampleGraph.Soviet();p.Language="english";p.NewName="";p.Colors.Clear();p.Shape=1;
            p.Flags.Add(new PathFlag{Path=1,Query="Austria"});
            p.Flags.Add(new PathFlag{Path=2,Query="Austria"});
            p.Events.Items.Add(new StoryEvent{World=true,Title="The docks",Desc="Reopen the port.",Option="Very well.",PhotoQuery="Docks 1936",Effect="navy",Focus=1});
            var mock=new Mock();
            Check(PortraitSearch.FillMedia(p,null,CancellationToken.None,mock).GetAwaiter().GetResult()==0&&mock.Calls==4,"photo and repeated flag");
            Check(p.Flags.All(f=>f.Art.Source.EndsWith("=11"))&&p.Events.Items[0].Photo.Source.EndsWith("=12"),"media credit");
            Reject(()=>PortraitSearch.Media("https://example.com",true,CancellationToken.None,mock).GetAwaiter().GetResult());
            Check(mock.Calls==4&&!PathFlags.SafePath(@"gfx\flags\..\other.tga")&&!PathFlags.SafePath(@"gfx\flags\GER.tga"),"restricted destinations");
            Check(PathFlags.SafePath(@"gfx\flags\small\FF_SOV_path1_state.tga"),"small path");
            Reject(()=>MediaArt.FromBytes(new byte[64],false,false));
            var art=MediaArt.FromBytes(Sample(),false,false,null,150,30,65);
            using(var image=art.Preview(false))Check(image.Width==210&&image.Height==176,"domestic preview");
            string root=Path.Combine(spool,"images050");Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root,"descriptor.mod"),"name=\""+Install.Name+"\"\n");
            p.Check();
            Install.Commit(root,p);
            string folder=Path.Combine(root,@"gfx\flags");
            string tree=File.ReadAllText(Path.Combine(root,Install.Owned[0]));
            for(int i=1;i<=2;i++){
                string key="FF_SOV_path"+i+"_state",file=key+".tga";
                Check(tree.Contains("set_cosmetic_tag = "+key),"flag-only cosmetic tag");
                Tga(Path.Combine(folder,file),82,52);
                Tga(Path.Combine(folder,"medium",file),41,26);
                Tga(Path.Combine(folder,"small",file),10,7);
            }
            var dds=File.ReadAllBytes(Path.Combine(root,StoryEvents.Texture(1)));
            Check(dds.Length==128+397*153*4&&BitConverter.ToInt32(dds,12)==153&&BitConverter.ToInt32(dds,16)==397,"world news texture");
            string small=Path.Combine(folder,"small","FF_SOV_path2_state.tga");
            byte[] raw=File.ReadAllBytes(small);File.AppendAllText(small,"changed");
            Reject(()=>Install.RestoreAt(root));
            File.WriteAllBytes(small,raw);
            var project=Install.RestoreAt(root);
            Check(Directory.GetFiles(Path.GetDirectoryName(project),"*.tga.bak").Length==6,"distinct backup names");
            Check(!Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Any(),"flags restored");
            var restored=Plan.Load(project);
            Check(restored.Flags[1].Art.Source==p.Flags[1].Art.Source&&restored.Events.Items[0].Photo.HasImage,"saved image roundtrip");
            Install.Commit(root,restored);Install.Commit(root,Demo.Soviet());
            Check(!File.Exists(small)&&!File.Exists(Path.Combine(root,StoryEvents.EventFile)),"replace with legacy");
            Install.RestoreAt(root);
            var opt=new EventOptions{Domestic=true,Flags=true,World=true};
            var w=new Writer{LeaderOn=true,PortraitOn=true};
            string name="/leader Grace Holloway";
            var b=new Billing{Limit=2m};
            string m="google/gemini-3.7-flash";
            var baseQ=w.Quote(2,m,"USA",name,22,2,2,b);
            var ext=EventAI.Quote(opt,2,m,"USA",name,22,2,b);
            var total=w.Quote(2,m,"USA",name,22,2,2,b,null,opt);
            Check(total.Reserve==baseQ.Reserve+ext.Reserve&&total.Cost==baseQ.Cost+ext.Cost&&total.Fits,"combined estimate");
            Check(w.Calls(22,2,2,m,null,name,opt)==2,"one extra text call");
            b.Limit=baseQ.Reserve;
            Check(!w.Quote(2,m,"USA",name,22,2,2,b,null,opt).Fits,"combined limit");
            Console.WriteLine("0.5 image search, crop, three TGA sizes, archive/rollback, cumulative budget OK");
        }
    }
}
