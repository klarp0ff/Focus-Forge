using System;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Forge {
    internal partial class Plan {
        public List<string> Colors=new List<string>();
        public string MapColor(int index){return Colors!=null&&index>=0&&index<Colors.Count?Colors[index]??"":"";}
        public void SetMapColor(int index,string value){
            if(index<0||index>=Math.Max(1,Paths))throw new InvalidDataException(Lang.T("Проверь номер пути.","Check the path number."));
            if(Colors==null)Colors=new List<string>();
            while(Colors.Count<=index)Colors.Add("");
            Colors[index]=MapColors.Check(value);
        }
    }
    internal static class MapColors {
        internal const string Relative=@"common\countries\cosmetic.txt";
        public static string Check(string s){
            if(String.IsNullOrEmpty(s))return "";
            if(!Regex.IsMatch(s,@"\A#[0-9A-Fa-f]{6}\z"))throw new InvalidDataException(Lang.T("Цвет должен иметь вид #3977A5.","Use #3977A5 format for the map color."));
            return s.ToUpperInvariant();
        }
        public static void Validate(Plan p){
            if(p.Colors==null)p.Colors=new List<string>();
            if(p.Colors.Count>Math.Max(1,p.Paths))throw new InvalidDataException(Lang.T("Цветов больше, чем путей.","More colors than political paths."));
            for(int i=0;i<p.Colors.Count;i++)p.Colors[i]=Check(p.Colors[i]);
        }
        public static string Default(Plan p,int index){
            var regime=index==0?p.Regime:p.Alternatives[index-1].Regime;
            string[] palette;
            switch(regime){
                case "communism":palette=new[]{"#B44541","#962E48","#CC6249"};break;
                case "democratic":palette=new[]{"#427CB5","#328F93","#5B76A3"};break;
                case "anarchism":palette=new[]{"#383A43","#463D51","#394E4C"};break;
                case "fascism":palette=new[]{"#775E43","#655344","#966143"};break;
                case "neutrality":palette=new[]{"#78639B","#54826E","#A07653"};break;
                default:palette=new[]{"#547F82","#8F7396","#AD8852"};break;
            }
            return palette[index%palette.Length];
        }
        public static void Assign(Plan p){
            for(int i=0;i<Math.Max(1,p.Paths);i++){
                var regime=i==0?p.Regime:p.Alternatives[i-1].Regime;
                string state=i==0?p.NewName:p.Alternatives[i-1].NewName;
                if(regime!="keep"||!String.IsNullOrWhiteSpace(state))p.SetMapColor(i,Default(p,i));
            }
        }
        public static string Summary(Plan p){
            if(p==null||p.Colors==null||!p.Colors.Any(c=>!String.IsNullOrEmpty(c)))return "";
            return Lang.T("Цвет карты задан. Моды, меняющие common/countries/cosmetic.txt, могут конфликтовать.","Map color enabled. Other mods changing common/countries/cosmetic.txt may conflict.");
        }
        public static void Write(Plan p,string folder){
            if(Summary(p)=="")return;
            Validate(p);
            string source=Path.Combine(Countries.Game??"",Relative);
            if(String.IsNullOrEmpty(Countries.Game)||!File.Exists(source))
                throw new IOException(Lang.T("Не найден файл цветов HOI4. Проверь установку игры или отключи цвет карты.","HOI4 color definitions were not found. Check the game installation or disable map colors."));
            var add=new StringBuilder("\n# Focus Forge\n");
            for(int i=0;i<p.Colors.Count;i++){
                string value=p.MapColor(i);
                if(value=="")continue;
                string key="FF_"+p.Tag+(p.Paths>0?"_path"+(i+1):"")+"_state";
                var channels=Enumerable.Range(0,3).Select(j=>Convert.ToInt32(value.Substring(1+j*2,2),16));
                string rgb="rgb { "+string.Join(" ",channels)+" }";
                add.AppendLine(key+" = { color = "+rgb+" color_ui = "+rgb+" }");
            }
            // HOI4 reads this particular shared filename. Build a local override from
            // the installed version only and preserve all of its original bytes.
            string file=Path.Combine(folder,Relative);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            using(var input=File.OpenRead(source))
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                input.CopyTo(output);
                var buf=Encoding.ASCII.GetBytes(add.ToString());
                output.Write(buf,0,buf.Length);
            }
        }
    }
}
