using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge {
    internal partial class Plan {
        public List<Leader> OtherLeaders=new List<Leader>();
        public bool LeadersReviewed;
        public Leader LeaderAt(int i){
            if(i==0)return Chief;
            return i<1||OtherLeaders==null||i>OtherLeaders.Count?null:OtherLeaders[i-1];
        }
        public string LeaderName(int i){var leader=LeaderAt(i);return leader==null?"":leader.Name;}
        public void SetLeader(int i,Leader value){
            if(i<0||i>=Math.Max(1,Paths))throw new InvalidDataException(Lang.T("Проверьте номер политического пути.","Check the political path number."));
            if(i==0){Chief=value;return;}
            if(OtherLeaders==null)OtherLeaders=new List<Leader>();
            while(OtherLeaders.Count<i)OtherLeaders.Add(null);
            OtherLeaders[i-1]=value;
        }
        void CheckLeaders(){
            if(OtherLeaders==null)OtherLeaders=new List<Leader>();
            if(OtherLeaders.Count>Math.Max(0,Paths-1))throw new InvalidDataException(Lang.T("В проекте лишние лидеры.","The project has more leaders than political paths."));
            if(Chief!=null)Chief.Validate();
            foreach(var l in OtherLeaders)if(l!=null)l.Validate();
        }
    }

    internal static class Succession {
        public static bool FemaleName(string name){
            var n=(name??"").Trim().Split(' ')[0];
            return Regex.IsMatch(n,@"(?i)^(?!Илья$|Никита$|Лука$|Фома$|Данила$|Миша$|Кузьма$).+[ая]$");
        }
        // Old projects only described candidates in prose. Require a matching
        // surname in the path title/party and a verb, not just two capital letters.
        public static int Import(Plan p){
            if(p==null||p.LeadersReviewed||p.Paths==0)return 0;
            var choices=Layout.Choices(p.LayoutInfo());
            int imported=0;
            for(int i=0;i<choices.Count;i++){
                if(p.LeaderAt(i)!=null)continue;
                Focus f=p.Nodes[choices[i]];
                var m=Regex.Match(f.Desc,@"^([А-ЯЁA-Z][а-яёa-z-]+ ([А-ЯЁA-Z][а-яёa-z-]{3,})) (?:предлагает|призывает|возглав|берёт|берет|объявля|обеща|требу|становится|выступа|получа|приход|настаива|формиру|созда|ведёт|ведет|провозглаша|собира|proposes|calls for|leads|promises|declares|takes|becomes|urges|demands|announces|forms|heads|gathers)");
                if(!m.Success||m.Groups[1].Value.Length>60)continue;
                var surname=m.Groups[2].Value;
                string heading=f.Name+" "+(i==0?p.Party:p.Alternatives[i-1].Party);
                if(heading.IndexOf(surname.Substring(0,Math.Max(4,surname.Length-2)),StringComparison.OrdinalIgnoreCase)<0)continue;
                string name=m.Groups[1].Value;
                p.SetLeader(i,new Leader{Name=name,Bio=Bio(f.Desc),Female=FemaleName(name)});
                imported++;
            }
            p.LeadersReviewed=true;
            return imported;
        }
        public static string Bio(string s){return s.Length>400?s.Substring(0,397)+"...":s;}
        public static void Write(Plan plan,string prefix,string folder){
            var chars=new StringBuilder("characters = {\n");
            var pictures=new List<Leader>();
            bool any=false;
            for(int j=0;j<Math.Max(1,plan.Paths);j++){
                var l=plan.LeaderAt(j);
                if(l==null)continue;
                any=true;
                string token=prefix+(plan.Paths>0?"_path"+(j+1):"")+"_leader";
                string sprite=l.Female?"GFX_portrait_unknown_female":"GFX_portrait_unknown";
                if(l.HasImage){pictures.Add(l);sprite=Leader.Sprite(pictures.Count);}
                chars.Append("    "+token+" = {\n        name = "+token+"\n");
                if(l.Female)chars.Append("        gender = female\n");
                chars.Append("        portraits = { civilian = { large = "+sprite+" } }\n    }\n");
            }
            if(!any)return;
            var file=Path.Combine(folder,Leader.CharacterFile);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file,chars.AppendLine("}").ToString(),new UTF8Encoding(false));
            Leader.ExportAll(folder,pictures);
        }
    }
}
