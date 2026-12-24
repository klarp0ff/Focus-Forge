using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge
{
    // Called on the UI thread. All resources are resolved against the local game,
    // read in place and held only in this process. No game art is part of the build.
    internal static class Skin
    {
        private const string UI = "interface/";
        private const string Tiles = UI + "tiles/";
        private static readonly Dictionary<string,Bitmap> images =
            new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int,Dictionary<char,Glyph>> fonts =
            new Dictionary<int,Dictionary<char,Glyph>>();

        private static string GameFile(string relative, string suffix)
        {
            string game = Countries.Game;
            if (string.IsNullOrEmpty(game) || string.IsNullOrEmpty(relative) ||
                !Regex.IsMatch(relative, @"\A[A-Za-z0-9_-]+(?:[/\\][A-Za-z0-9_-]+)*\z"))
                return null;
            return Path.Combine(game, "gfx", relative.Replace('/', '\\') + suffix);
        }

        private static Bitmap Load(string relative)
        {
            string path = GameFile(relative, ".dds");
            if (path == null || !File.Exists(path)) return null;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var file = new BinaryReader(stream))
            {
                byte[] header = file.ReadBytes(128);
                if (header.Length != 128) return null;
                Func<int,int> get = at => BitConverter.ToInt32(header, at);
                // Legacy DDS, top mip only, uncompressed BGRA8.
                if (get(0)!=0x20534444 || get(4)!=124 || get(76)!=32 || get(84)!=0 ||
                    get(88)!=32 || get(92)!=0xff0000 || get(96)!=0xff00 || get(100)!=0xff ||
                    get(104)!=unchecked((int)0xff000000)) return null;
                int w = get(16), h = get(12);
                if (w<1 || h<1 || w>4096 || h>4096 || w*h>4194304 ||
                    stream.Length-128 < 4*w*h) return null;
                byte[] pixels = file.ReadBytes(4*w*h);
                if (pixels.Length!=4*w*h) return null;
                var b = new Bitmap(w,h,PixelFormat.Format32bppArgb);
                try
                {
                    var target = b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,b.PixelFormat);
                    try { Marshal.Copy(pixels,0,target.Scan0,pixels.Length); }
                    finally { b.UnlockBits(target); }
                    return b;
                }
                catch { b.Dispose(); throw; }
            }
        }

        private static Bitmap ImageFor(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Bitmap b;
            if (images.TryGetValue(name,out b)) return b;
            try { b = Load(name); }
            catch (IOException) { b = null; }
            catch (UnauthorizedAccessException) { b = null; }
            catch (ArgumentException) { b = null; }
            catch (ExternalException) { b = null; }
            images[name] = b;
            return b;
        }

        private static void Draw(Graphics g, Bitmap b, Rectangle dest, Rectangle source)
        {
            if (dest.Width<1 || dest.Height<1) return;
            if (source.Width==dest.Width && source.Height==dest.Height)
            {
                g.DrawImage(b,dest,source,GraphicsUnit.Pixel);
                return;
            }
            GraphicsState state = g.Save();
            try
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(b,dest,source,GraphicsUnit.Pixel);
            }
            finally { g.Restore(state); }
        }

        public static bool Sprite(Graphics g, string relativeToGfx, Rectangle dest)
        {
            Bitmap b = ImageFor(relativeToGfx);
            if (b==null || dest.Width<1 || dest.Height<1) return false;
            Draw(g,b,dest,new Rectangle(0,0,b.Width,b.Height));
            return true;
        }

        // Cache prepared, tiled panels of common sizes. A 29x29 row texture has a
        // 1x1 middle, so creating one draw call per tile would stall large windows.
        private static readonly Dictionary<string,Bitmap> panels = new Dictionary<string,Bitmap>();
        private static readonly Queue<string> order = new Queue<string>();
        private static int panelPixels;

        private static int[] Axis(int size, int source, int border, bool repeat)
        {
            int inset = Math.Min(size/2,border);
            int span = Math.Max(1,source-2*border);
            int[] map = new int[size];
            for (int i=0;i<size;i++)
            {
                if (i<inset) map[i]=i;
                else if (i>=size-inset) map[i]=source-size+i;
                else map[i]=border+(repeat ? (i-inset)%span : (i-inset)*span/(size-2*inset));
            }
            return map;
        }

        private static Bitmap Nine(Bitmap b, Size size, int bx, int by, bool repeat)
        {
            int w=size.Width, h=size.Height;
            int[] xs=Axis(w,b.Width,bx,repeat), ys=Axis(h,b.Height,by,repeat);
            int[] pixels=new int[b.Width*b.Height], line=new int[w];
            var source=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,b.PixelFormat);
            try { Marshal.Copy(source.Scan0,pixels,0,pixels.Length); }
            finally { b.UnlockBits(source); }
            var output=new Bitmap(w,h,PixelFormat.Format32bppArgb);
            try
            {
                var target=output.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,output.PixelFormat);
                try
                {
                    int rowWidth=b.Width;
                    for (int y=0;y<h;y++)
                    {
                        if (y==0 || ys[y]!=ys[y-1])
                        {
                            int row=ys[y]*rowWidth;
                            for (int x=0;x<w;x++) line[x]=pixels[row+xs[x]];
                        }
                        Marshal.Copy(line,0,IntPtr.Add(target.Scan0,target.Stride*y),w);
                    }
                }
                finally { output.UnlockBits(target); }
                return output;
            }
            catch { output.Dispose(); throw; }
        }

        private static void Panel(Graphics g,Rectangle r,string name,int bx,int by,bool tile,int top,int bottom)
        {
            if (r.Width<1 || r.Height<1) return;
            Bitmap src=ImageFor(name);
            if (src==null || src.Width<=2*bx || src.Height<=2*by)
            {
                const int opaque = unchecked((int)0xff000000);
                using (var fill=new LinearGradientBrush(r,Color.FromArgb(top|opaque),
                    Color.FromArgb(bottom|opaque),90f)) g.FillRectangle(fill,r);
                using (var edge=new Pen(Color.FromArgb(95,99,90,73)))
                    g.DrawRectangle(edge,r.X,r.Y,r.Width-1,r.Height-1);
                return;
            }
            if (r.Size==src.Size || (long)r.Width*r.Height>6000000)
            {
                Draw(g,src,r,new Rectangle(Point.Empty,src.Size));
                return;
            }
            string key=name+"|"+r.Width+"x"+r.Height;
            Bitmap panel;
            if (!panels.TryGetValue(key,out panel))
            {
                while (order.Count>0 && (order.Count>=48 || panelPixels+r.Width*r.Height>6000000))
                {
                    string old=order.Dequeue();
                    Bitmap evict=panels[old];
                    panelPixels-=evict.Width*evict.Height;
                    panels.Remove(old);
                    evict.Dispose();
                }
                panel=Nine(src,r.Size,bx,by,tile);
                panels[key]=panel;
                order.Enqueue(key);
                panelPixels+=r.Width*r.Height;
            }
            g.DrawImageUnscaled(panel,r.Location);
        }

        public static void Window(Graphics g, Rectangle r)
        {
            Panel(g,r,Tiles+"tiled_window2_1b_border",64,64,true,0x353931,0x22241f);
        }
        public static void Row(Graphics g, Rectangle r)
        {
            Panel(g,r,Tiles+"tiled_generic_bg_1",14,14,true,0x171816,0x1e1e1b);
        }
        public static void Header(Graphics g, Rectangle r)
        {
            Panel(g,r,Tiles+"tiled_header_1",8,8,true,0x494435,0x302d27);
        }
        public static void Field(Graphics g, Rectangle r)
        {
            Panel(g,r,Tiles+"tiled_decisions_bg_small",16,16,true,0x141413,0x242421);
        }
        public static void Button(Graphics g, Rectangle r, bool hover, bool pressed, bool enabled)
        {
            Panel(g,r,UI+"button_123x34",10,8,false,0x485746,0x293526);
            if (r.Width<5 || r.Height<5 || (enabled && !hover && !pressed)) return;
            Color color = !enabled ? Color.FromArgb(140,24,24,23) :
                pressed ? Color.FromArgb(68,0,0,0) : Color.FromArgb(35,222,238,156);
            using (var fill=new SolidBrush(color)) g.FillRectangle(fill,Rectangle.Inflate(r,-2,-2));
        }
        public static void Arrow(Graphics g, Rectangle rect, bool right)
        {
            Bitmap b=ImageFor(UI+"scrollbar_"+(right?"right":"left")+"button");
            if (b!=null)
            {
                Draw(g,b,rect,new Rectangle(0,0,b.Width/4,b.Height));
                return;
            }
            if (rect.Width<1 || rect.Height<1) return;
            Field(g,rect);
            int x=rect.X+rect.Width/2, y=rect.Y+rect.Height/2;
            int dx=(right?1:-1)*Math.Min(5,rect.Width/4), dy=Math.Min(6,rect.Height/3);
            using (var fill=new SolidBrush(Color.FromArgb(230,180,102)))
                g.FillPolygon(fill,new[]{new Point(x-dx,y-dy),new Point(x+dx,y),new Point(x-dx,y+dy)});
        }
        public static void Slider(Graphics g, Rectangle rect, double fraction)
        {
            if (rect.Width<10 || rect.Height<5) return;
            fraction=double.IsNaN(fraction)?0:Math.Max(0,Math.Min(1,fraction));
            int y=rect.Y+rect.Height/2;
            int ah=Math.Min(21,rect.Height), aw=Math.Min(23,rect.Width/3);
            Panel(g,rect,UI+"custom_difficulty_slider_bg",8,6,false,0x151713,0x20231e);
            int left=rect.X+aw+3, right=rect.Right-aw-3;
            int trackHeight=Math.Min(12,rect.Height);
            Panel(g,new Rectangle(left,y-trackHeight/2,right-left,trackHeight),
                  UI+"scroll_track_horisontal",4,4,true,0x0f100f,0x2d3029);
            int d=Math.Max(0,Math.Min(16,Math.Min(right-left,rect.Height)));
            int x=left+(int)Math.Round((right-left-d)*fraction);
            var knob=new Rectangle(x,y-d/2,d,d);
            if (!Sprite(g,UI+"scroll_drager",knob)) g.FillRectangle(Brushes.DimGray,knob);
            Arrow(g,new Rectangle(rect.X+2,y-ah/2,aw,ah),false);
            Arrow(g,new Rectangle(rect.Right-aw-2,y-ah/2,aw,ah),true);
        }
        public static void Scroll(Graphics g,Rectangle r,bool vertical,double fraction){
            int n=vertical?r.Height:r.Width;
            if(n<50)return;
            Panel(g,r,UI+(vertical?"scrollbar_vertical_bg":"scrollbar_horisontal_bg"),vertical?0:52,vertical?52:0,true,0x151514,0x23211f);
            var start=vertical?new Rectangle(0,0,r.Width,16):new Rectangle(0,0,16,r.Height);
            var end=start;end.Offset(vertical?0:n-16,vertical?n-16:0);
            if(!Sprite(g,UI+(vertical?"scroll_up":"scroll_left"),start))g.FillRectangle(Brushes.Gray,Rectangle.Inflate(start,-3,-3));
            if(!Sprite(g,UI+(vertical?"scroll_down":"scroll_right"),end))g.FillRectangle(Brushes.Gray,Rectangle.Inflate(end,-3,-3));
            var dot=start;int x=16+(int)Math.Round((n-48)*Math.Min(1,Math.Max(0,fraction)));
            dot.Offset(vertical?0:x,vertical?x:0);
            if(!Sprite(g,UI+"scroll_drager",dot))g.FillEllipse(Brushes.Silver,Rectangle.Inflate(dot,-1,-1));
        }

        private sealed class Glyph
        {
            public Bitmap Page;
            public Rectangle Source;
            public int X, Y, Advance;
        }
        private static readonly Regex GlyphInfo = new Regex(
            @"^char\s+id=(\d+)\s+x=(\d+)\s+y=(\d+)\s+width=(\d+)\s+height=(\d+)\s+xoffset=(-?\d+)\s+yoffset=(-?\d+)\s+xadvance=(-?\d+)");
        private static Dictionary<char,Glyph> FontFor(int size)
        {
            Dictionary<char,Glyph> glyphs;
            if (fonts.TryGetValue(size,out glyphs)) return glyphs;
            string face = size==16?"hoi_16mbs":size==18?"hoi_18mbs":size==20?"hoi_20bs":size==26?"hoi_26mbs":null;
            if (face==null) return null;
            glyphs=new Dictionary<char,Glyph>();
            fonts[size]=glyphs;
            foreach (string suffix in new[]{"","_cryllic"})
            {
                string path="fonts/"+face+suffix;
                Bitmap page=ImageFor(path);
                if (page==null) continue;
                try
                {
                    foreach (string line in File.ReadLines(GameFile(path,".fnt"),Encoding.UTF8))
                    {
                        Match m=GlyphInfo.Match(line);
                        if (!m.Success) continue;
                        int[] a=new int[8];
                        bool valid=true;
                        for (int i=0;i<a.Length;i++)
                            if (!int.TryParse(m.Groups[i+1].Value,out a[i])) valid=false;
                        if (!valid || a[0]>65535 || a[1]>page.Width-a[3] || a[2]>page.Height-a[4] ||
                            a[7]<0 || a[7]>100 || a[5]<-64 || a[5]>64 || a[6]<-64 || a[6]>64) continue;
                        glyphs[(char)a[0]]=new Glyph {Page=page,Source=new Rectangle(a[1],a[2],a[3],a[4]),
                                                      X=a[5],Y=a[6],Advance=a[7]};
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return glyphs;
        }

        public static bool Caption(Graphics g, string text, Rectangle r, int size, bool center)
        {
            if (string.IsNullOrEmpty(text)) return true;
            if (r.Width<1 || r.Height<1 || text.Length>4096) return false;
            var glyphs=FontFor(size);
            if (glyphs==null || glyphs.Count==0) return false;
            int width=0;
            Glyph c;
            foreach (char ch in text)
            {
                if (char.IsControl(ch) || !glyphs.TryGetValue(ch,out c)) return false;
                width+=c.Advance;
                if (width>r.Width) return false;
            }
            int x=r.X+(center?(r.Width-width)/2:0), y=r.Y+(r.Height-size)/2;
            var state=g.Save();
            try
            {
                g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.SetClip(r,CombineMode.Intersect);
                foreach (char ch in text)
                {
                    c=glyphs[ch];
                    if (ch!=' ' && c.Source.Width>0 && c.Source.Height>0)
                        g.DrawImage(c.Page,new Rectangle(x+c.X,y+c.Y,c.Source.Width,c.Source.Height),c.Source,GraphicsUnit.Pixel);
                    x+=c.Advance;
                }
            }
            finally { g.Restore(state); }
            return true;
        }
    }
}
