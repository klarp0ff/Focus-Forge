using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Forge {
    internal static class PortraitSearchTests {
        const string Thumb="https://upload.wikimedia.org/wikipedia/commons/thumb/a/a1/Archive.jpg/500px-Archive.jpg";
        static void Check(bool ok,string field){if(!ok)throw new Exception("Portrait search failed: "+field);}
        static void Reject(Action action){
            try{action();}catch(InvalidDataException){return;}
            throw new Exception("Invalid Commons input accepted.");
        }
        sealed class Mock:HttpMessageHandler {
            public int Calls;
            public bool Busy;
            public HttpStatusCode Code=HttpStatusCode.OK;
            public byte[] Bytes;
            public string Kind;
            public Uri Last;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
                Check(req.Method==HttpMethod.Get&&req.Headers.Authorization==null&&req.Content==null,"no credentials or body");
                Calls++;Last=req.RequestUri;
                var reply=new HttpResponseMessage(Code){Content=new ByteArrayContent(Busy&&Calls==1?
                    Encoding.UTF8.GetBytes("{\"error\":{\"code\":\"cirrussearch-too-busy-error\"}}"):Bytes)};
                reply.Content.Headers.ContentType=new MediaTypeHeaderValue(Kind);
                return Task.FromResult(reply);
            }
        }
        static object Page(int id,string license,string thumb,string copyright="False",string desc="Portrait photograph"){
            return new{pageid=id,title="File:Archive.jpg",imageinfo=new[]{new{mime="image/jpeg",thumburl=thumb,
                extmetadata=new{LicenseShortName=new{value=license},Copyrighted=new{value=copyright},ImageDescription=new{value=desc},
                    Artist=new{value="<b>Photographer</b> &amp; Archive"}}}}};
        }
        static byte[] Sample(ImageFormat format){
            using(var bitmap=new Bitmap(100,480))
            using(var stream=new MemoryStream()){
                using(var g=Graphics.FromImage(bitmap)){g.Clear(Color.Blue);g.FillRectangle(Brushes.Red,0,0,100,170);}
                bitmap.Save(stream,format);return stream.ToArray();
            }
        }
        public static void Run(){
            var ct=CancellationToken.None;
            var data=new{query=new{pages=new[]{
                Page(11,"CC0",Thumb),Page(12,"Public domain",Thumb),Page(13,"CC BY-SA 4.0",Thumb),
                Page(14,"CC0","http://upload.wikimedia.org/no.jpg"),Page(15,"Public domain",Thumb,"True"),
                Page(16,"CC0",Thumb,"False","Cartoon character illustration"),
                Page(17,"CC0",Thumb.Replace("wikimedia.org","wikimedia.org.example.org")),
                Page(18,"CC0",Thumb+"?file=unknown"),Page(19,"CC0",Thumb.Replace("/thumb/","/other/../thumb/")),
                Page(20,"Public domain",Thumb.Replace("upload.","thumb.")+"?utm_source=commons.wikimedia.org&utm_campaign=imageinfo&utm_content=thumbnail")
            }}};
            using(var mock=new Mock{Kind="application/json",Bytes=Encoding.UTF8.GetBytes(Plan.Json().Serialize(data))}){
                Reject(()=>PortraitSearch.Search("Name/war test",ct,mock).GetAwaiter().GetResult());
                Check(mock.Calls==0,"invalid queries never go online");
                var items=PortraitSearch.Search("Anna North",ct,mock).GetAwaiter().GetResult();
                Check(mock.Calls==1&&items.Count==3&&mock.Last.Host=="commons.wikimedia.org"&&mock.Last.Scheme=="https","restricted search");
                Check(items[0].Artist=="Photographer & Archive"&&items[1].License=="Public domain","credit");
                Check(items[2].Thumb==Thumb.Replace("upload.","thumb."),"Commons thumbnail URL");
                Check(items.All(p=>p.Cached==null),"search does not download all photos");
                mock.Code=HttpStatusCode.Redirect;
                Reject(()=>PortraitSearch.Photo(items[0],ct,mock).GetAwaiter().GetResult());
                mock.Code=HttpStatusCode.OK;
                Reject(()=>PortraitSearch.Photo(items[0],ct,mock).GetAwaiter().GetResult());
                mock.Kind="image/jpeg";mock.Bytes=Sample(ImageFormat.Jpeg);
                var bytes=PortraitSearch.Photo(items[0],ct,mock).GetAwaiter().GetResult();
                Check(mock.Last.Host=="upload.wikimedia.org"&&mock.Calls==4,"photo host");
                PortraitSearch.Photo(items[0],ct,mock).GetAwaiter().GetResult();
                Check(mock.Calls==4,"cache");
                var image=new Leader{Name="Anna North",Bio="Archive portrait."};
                image.SetPortrait(bytes);
                using(var view=image.Preview())Check(view.Width==156 && view.Height==210 && view.GetPixel(70,80).R>210,"top-biased crop");
                items[0].Credit(image);image.Validate();
                var saved=Plan.Json().Deserialize<Leader>(Plan.Json().Serialize(image));
                saved.Validate();
                Check(saved.PortraitSource=="https://commons.wikimedia.org/?curid=11"&&saved.PortraitLicense=="CC0","credit persists");
                saved.PortraitSource="https://other.invalid/?curid=11";Reject(saved.Validate);
                saved.SetPortrait(Sample(ImageFormat.Png),50,100,190);saved.Validate();
                using(var view=saved.Preview())Check(view.GetPixel(70,80).B>210,"manual framing");
                Check(saved.PortraitSource==null && saved.PortraitArtist==null && saved.PortraitLicense==null&&saved.PortraitTitle==null,"local photo clears metadata");
                saved.CopyArt(image);saved.Validate();saved.CopyArt(null);saved.Validate();
                Check(!saved.HasImage && saved.PortraitSource==null,"clear");
                Reject(()=>saved.SetPortrait(bytes,-1));
                mock.Kind="image/png";mock.Bytes=new byte[24];
                Reject(()=>PortraitSearch.Photo(items[1],ct,mock).GetAwaiter().GetResult());
            }
            using(var mock=new Mock{Busy=true,Kind="application/json",Bytes=Encoding.UTF8.GetBytes(Plan.Json().Serialize(data))}){
                var items=PortraitSearch.Search("Anna North",ct,mock).GetAwaiter().GetResult();
                Check(mock.Calls==2&&mock.Last.Query.Contains("generator=allpages")&&items.Count==3,"fallback when Commons is busy");
            }
            Console.WriteLine("Commons mock, license checks, portrait metadata and crop OK");
        }
    }
}
