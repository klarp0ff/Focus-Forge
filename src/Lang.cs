using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace Forge {
    internal static class Lang {
        static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FocusForge","language.txt");
        static bool testing,english=Load();
        static bool Load(){try{return File.Exists(Settings)&&File.ReadAllText(Settings).Trim()=="english";}catch(Exception){return false;}}
        public static bool En{get{return english;}}
        public static string Code{get{return En?"english":"russian";}}
        public static void Test(bool en){testing=true;english=en;}
        public static void Set(bool en){
            english=en;
            if(testing)return;
            try{Directory.CreateDirectory(Path.GetDirectoryName(Settings));File.WriteAllText(Settings,Code,Encoding.ASCII);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        public static string Clean(string s){
            if(String.IsNullOrEmpty(s))return s??"";
            return s.Replace("<<","'").Replace(">>","'").Replace('\u00ab','\'').Replace('\u00bb','\'')
                .Replace('\u2014','-').Replace('\u2013','-').Replace('\u201c','\'').Replace('\u201d','\'')
                .Replace('\u201e','\'').Replace('\u2018','\'').Replace('\u2019','\'');
        }
        public static string T(string ru,string en){return Clean(En?en:ru);}
        static readonly Lazy<Dictionary<string,string>> EnglishNames=new Lazy<Dictionary<string,string>>(()=>{
            var m=new Dictionary<string,string>{
                {"SOV","Soviet Union"},{"GER","Germany"},{"FRA","France"},{"USA","United States"},{"JAP","Japan"},{"ENG","United Kingdom"},
                {"ITA","Italy"},{"POL","Poland"},{"FIN","Finland"},{"SPR","Spain"},{"CHI","China"},{"PRC","Communist China"},
                {"TUR","Turkey"},{"CAN","Canada"},{"BRA","Brazil"},{"MEX","Mexico"},{"BEL","Belgium"},{"GRE","Greece"},
                {"YUG","Yugoslavia"},{"CZE","Czechoslovakia"},{"HUN","Hungary"},{"ROM","Romania"},{"BUL","Bulgaria"},{"POR","Portugal"},
                {"AUS","Austria"},{"SWE","Sweden"},{"NOR","Norway"},{"DEN","Denmark"},{"HOL","Netherlands"},{"RAJ","British India"}
            };
            try{
                var re=new Regex("^\\s*([A-Z]{3}):[0-9]*\\s*\"([^\"$]+)\"");
                foreach(var line in File.ReadLines(Path.Combine(Countries.Game,"localisation","english","countries_l_english.yml"),Encoding.UTF8)){
                    var match=re.Match(line);if(match.Success&&!m.ContainsKey(match.Groups[1].Value))m[match.Groups[1].Value]=Clean(match.Groups[2].Value);
                }
            }catch(Exception){}
            return m;
        });
        public static string Country(string tag){return Country(tag,En);}
        public static string Country(string tag,bool en){
            if(tag==null)return "";
            string label;
            if(!en)return Countries.All.TryGetValue(tag,out label)?Clean(label):tag;
            if(EnglishNames.Value.TryGetValue(tag,out label))return label;
            return Countries.All.TryGetValue(tag,out label)&&!Regex.IsMatch(label,@"\p{IsCyrillic}")?Clean(label):tag;
        }
    }
}
