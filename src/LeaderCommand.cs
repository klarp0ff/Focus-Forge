using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;

namespace Forge {
    internal sealed class LeaderCommand {
        public int PathIndex;
        public string Name,Source;
        static readonly Regex Token=new Regex(@"(?i)(?<![\w/])/leader(?![\w])");
        public static bool HasMain(string prompt){
            return Token.Matches(prompt??"").Cast<Match>().Any(m=>!Regex.IsMatch(prompt.Substring(m.Index+m.Length),@"^[ \t]+(?:[2-9]|[1-9][0-9]+)[ \t]+"));
        }
        public static LeaderCommand Parse(string text){
            var m=Regex.Match((text??"").Trim(),@"(?i)^/leader[ \t]+(?:(\d+)[ \t]+)?([^\r\n]+)$");
            int path=1;
            if(!m.Success||m.Groups[1].Success&&(!int.TryParse(m.Groups[1].Value,out path)||path<1))
                throw new InvalidDataException(Lang.T("Введи /leader и имя на одной строке.","Type /leader followed by a name on the same line."));
            string[] parts=Regex.Split(m.Groups[2].Value,@"(?i)[ \t]+from[ \t]+");
            string name=Plan.Clean(Lang.Clean(parts[0]).Trim().Trim('"','\''),60);
            if(!Regex.IsMatch(name,@"\p{L}")||Regex.IsMatch(name,@"[/\\:*?]"))
                throw new InvalidDataException(Lang.T("После /leader нужно имя персонажа.","Enter a name after /leader."));
            string source=parts.Length>1?Plan.Clean(string.Join(" from ",parts.Skip(1)),120):"";
            return new LeaderCommand{PathIndex=path-1,Name=name,Source=source};
        }
        public static List<LeaderCommand> Read(string prompt,int paths){
            var list=new List<LeaderCommand>();
            foreach(Match token in Token.Matches(prompt??"")){
                string tail=prompt.Substring(token.Index+token.Length);
                int n=Regex.Match(tail,@"(?i)(?:[\r\n;]|[ \t]+/(?:war|civilwar|leader)\b|\z)").Index;
                var entry=Parse("/leader"+tail.Substring(0,n).TrimEnd(' ','.',','));
                if(entry.PathIndex>=Math.Max(1,paths))throw new InvalidDataException(Lang.T("Команда /leader указывает несуществующий путь.","The path number after /leader is out of range."));
                if(list.Any(c=>c.PathIndex==entry.PathIndex))throw new InvalidDataException(Lang.T("На каждый путь укажи только одного /leader.","Specify just one /leader per path."));
                list.Add(entry);
            }
            return list;
        }
        public static void Apply(Plan p,IList<LeaderCommand> commands){
            if(commands.Count==0)return;
            var choices=p.Paths>0?Layout.Choices(p.LayoutInfo()):new List<int>{Transitions.Index(p)};
            foreach(var cmd in commands){
                var old=p.LeaderAt(cmd.PathIndex);
                var f=p.Nodes[choices[cmd.PathIndex]];
                if(old!=null&&old.Name==cmd.Name)continue;
                string bio=Succession.Bio(f.Desc);
                if(old!=null&&!string.IsNullOrEmpty(old.Name)){
                    string prior=old.Name;
                    if(f.Name.Contains(prior)){
                        var next=f.Name.Replace(prior,cmd.Name);
                        if(next.Length<=55&&!p.Nodes.Any(item=>item.Name==next))f.Name=next;
                    }
                    var desc=f.Desc.Replace(prior,cmd.Name);
                    if(desc.Length<=420)f.Desc=desc;
                    bio=Succession.Bio(desc);
                }
                p.SetLeader(cmd.PathIndex,new Leader{Name=cmd.Name,Bio=bio,Female=Succession.FemaleName(cmd.Name)});
            }
        }
    }

    internal static class Portraits {
        public static string Summary(Plan p){
            if(p==null)return "";
            var missing=Enumerable.Range(0,Math.Max(1,p.Paths)).Select(p.LeaderAt).Where(l=>l!=null&&!l.HasImage).Select(l=>l.Name).ToList();
            return missing.Count==0?"":Lang.T("Без портрета (в игре будет силуэт) - ","No portrait (the game will show a silhouette) - ")+String.Join(", ",missing.Take(4))+(missing.Count>4?" ...":"");
        }
        public static int Load(Plan p,string directory){
            if(!Directory.Exists(directory))return 0;
            int loaded=0;
            for(int i=0;i<Math.Max(1,p.Paths);i++){
                Leader l=p.LeaderAt(i);
                if(l==null||l.HasImage||String.IsNullOrEmpty(l.Name))continue;
                if(l.Name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||l.Name.StartsWith(".")||
                   Regex.IsMatch(l.Name,@"(?i)^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\.|$)"))continue;
                foreach(string ext in new[]{".png",".jpg",".jpeg"}){
                    var file=new FileInfo(Path.Combine(directory,l.Name+ext));
                    if(!file.Exists||(file.Attributes&FileAttributes.ReparsePoint)!=0||file.Length>16*1024*1024)continue;
                    try{l.SetPortrait(File.ReadAllBytes(file.FullName));loaded++;break;}
                    catch(IOException){}catch(InvalidDataException){}catch(UnauthorizedAccessException){}
                }
            }
            return loaded;
        }
    }
}
