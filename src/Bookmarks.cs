using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Forge {
    internal partial class Plan {
        // One-based node numbers in display order. Old projects default to Auto.
        public List<int> PreviewIds=new List<int>();
        public bool PreviewDisabled;
    }
    internal static class Bookmarks {
        internal static void Validate(Plan p){
            if(p.PreviewIds==null)p.PreviewIds=new List<int>();
            var ids=p.PreviewIds;
            if(ids.Count!=0&&(ids.Count!=3||ids.Distinct().Count()!=3||ids.Any(i=>i<1||i>p.Nodes.Count)))
                throw new InvalidDataException(Lang.T("Для карточки страны нужны три разных фокуса из этого дерева.","Choose three distinct focuses from this tree for the country card."));
        }
        // Prefer the opening crisis and the two choices, or three separate paths.
        // Classic trees get one political, one industrial and one army highlight.
        static IEnumerable<int> Candidates(Plan p,List<Spot> graph){
            if(p.Paths>0){
                var choices=Layout.Choices(graph);
                if(choices.Count==2)yield return 0;
                foreach(int i in choices)yield return i;
            }else{
                yield return Transitions.Index(p);
            }
            foreach(int group in (p.Paths>0?new[]{2,3,1,4,5}:new[]{3,2,1,4,5})){
                int i=graph==null?group*p.N():graph.FindIndex(s=>s.Group==group);
                if(i>=0&&i<p.Nodes.Count)yield return i;
            }
            for(int i=0;i<p.Nodes.Count;i++)yield return i;
        }
        internal static int[] Auto(Plan p,List<Spot> graph=null){
            if(p==null||p.Nodes==null||p.Nodes.Count<3)throw new InvalidDataException(Lang.T("Откройте дерево для выбора фокусов.","Open a tree to choose focuses."));
            if(graph==null&&(p.Paths>0||p.Flexible))graph=p.LayoutInfo();
            var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids=new List<int>();
            foreach(int i in Candidates(p,graph)){
                if(unique.Add(IconPicker.Pick(p.Nodes[i])))ids.Add(i+1);
                if(ids.Count==3)break;
            }
            if(ids.Count<3)foreach(int i in Candidates(p,graph)){
                if(!ids.Contains(i+1))ids.Add(i+1);
                if(ids.Count==3)break;
            }
            return ids.ToArray();
        }
        internal static int[] Selection(Plan p,List<Spot> graph=null){
            Validate(p);
            return p.PreviewIds.Count==3?p.PreviewIds.ToArray():Auto(p,graph);
        }
        internal static string[] FocusKeys(Plan p,List<Spot> graph=null){
            return Selection(p,graph).Select(i=>ModWriter.Id("FF_"+p.Tag,i-1)).ToArray();
        }
        static string Read(Plan p,out byte[] content,List<Spot> graph=null){
            content=null;
            string file=Path.Combine(Countries.Game??"",BookmarkFile.Relative);
            if(String.IsNullOrEmpty(Countries.Game)||!File.Exists(file))
                return Lang.T("Не найден файл сценария 1936 года. Карточка страны останется без изменений.","1936 scenario file not found. The country card will stay unchanged.");
            if(new FileInfo(file).Length>16*1024*1024)throw new InvalidDataException(Lang.T("Слишком большой файл сценария 1936 года.","The 1936 scenario file is too large."));
            if(BookmarkFile.Rewrite(File.ReadAllBytes(file),p.Tag,FocusKeys(p,graph),out content)==0){
                content=null;
                return Lang.T("В сценарии 1936 года у этой страны нет отдельной карточки. Дерево можно установить.","This country has no separate card in the 1936 scenario. The tree can still be installed.");
            }
            return "";
        }
        internal static string Status(Plan p){
            byte[] data;
            try{return Read(p,out data);}
            catch(IOException){}catch(InvalidDataException){}catch(UnauthorizedAccessException){}
            return Lang.T("Не удалось прочитать сценарий 1936 года. Отключите замену карточки или проверьте файлы игры.","Could not read the 1936 scenario. Disable the card override or check the game files.");
        }
        internal static string Summary(Plan p){
            if(p.PreviewDisabled)return Lang.T("Карточка страны 1936 года останется исходной.","The original 1936 country card will be kept.");
            string note=Status(p);
            if(note!="")return note;
            string names=String.Join("  /  ",Selection(p).Select(i=>p.Nodes[i-1].Name));
            return Lang.T("Карточка страны 1936 - ","1936 country card - ")+names+
                Lang.T("\nВозможен конфликт с модами, меняющими the_gathering_storm.txt.","\nMay conflict with mods that replace the_gathering_storm.txt.");
        }
        internal static void Write(Plan p,string folder,List<Spot> graph){
            if(p.PreviewDisabled)return;
            byte[] data;
            if(Read(p,out data,graph)!="")return;
            string path=Path.Combine(Path.GetFullPath(folder),BookmarkFile.Relative);
            for(string dir=Path.GetDirectoryName(path);dir!=null;dir=Path.GetDirectoryName(dir))
                if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException(Lang.T("Нельзя записать карточку страны через ссылку.","Cannot save the country card through a symbolic link."));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                output.Write(data,0,data.Length);
        }
    }
}
