using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Forge {
    internal sealed class Wars {
        public static string Instruction{get{return Lang.T("В каждом фокусе строка Conflict обычно пустая. Только для фактического начала конфликта поставь civilwar (мятеж против власти), civilwar communism / democratic / neutrality / fascism (идеология мятежников) или war TAG (объявление войны другой стране, TAG - код HOI4 из трёх букв). Например, war FRA. Война возможна по сюжету. Не ставь её в мирном сценарии, при обычной реформе или подготовке армии. Команда /civilwar требует гражданской войны на одном фокусе внутренней политики. /war требует реального объявления войны на одном фокусе внешней политики. Без указанной цели выбери подходящую существующую страну 1936 года. Назови страну в описании. Не повторяй один конфликт в других частях дерева.","Leave Conflict empty on most focuses. Only use civilwar when a rebellion starts, civilwar communism / democratic / neutrality / fascism to specify the rebel ideology, or war TAG to declare war on a country with a three-letter HOI4 tag. Example: war FRA. Start a conflict only if the story calls for it. Avoid it in peaceful scenarios, routine reforms and army preparations. The /civilwar command requires a civil war on one domestic focus. The /war command requires a real declaration of war on one foreign policy focus. If the target is missing, choose a suitable country that exists in 1936. Name the country in the description. Never repeat a conflict elsewhere in the tree.");}}
        static readonly string[] Sides={"auto","communism","democratic","neutrality","fascism"};
        static readonly Regex Command=new Regex(@"(?<![\p{L}\d_/])/(civilwar|war)(?![\p{L}\d_])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        readonly List<string> targets=new List<string>();
        bool needsWar;
        string side;
        public static Wars Read(string prompt,string home){
            var request=new Wars();
            prompt=prompt??"";
            foreach(Match match in Command.Matches(prompt)){
                string after=prompt.Substring(match.Index+match.Length);
                var arg=Regex.Match(after,@"^[ \t:=]*(?:против\s+|against\s+|на\s+|с\s+)?([\p{L}-]+)",RegexOptions.IgnoreCase);
                string word=arg.Groups[1].Value;
                if(match.Groups[1].Value.Equals("civilwar",StringComparison.OrdinalIgnoreCase)){
                    string token=word.ToLowerInvariant();
                    if(!Sides.Contains(token))token="auto";
                    if(request.side!=null&&token!="auto"&&request.side!="auto"&&request.side!=token)
                        throw new InvalidDataException(Lang.T("Для /civilwar укажи одну идеологию мятежников.","Choose one rebel ideology for /civilwar."));
                    if(request.side==null||token!="auto")request.side=token;
                    continue;
                }
                request.needsWar=true;
                if(word.Length==0)continue;
                string tag=word.ToUpperInvariant();
                if(!Countries.All.ContainsKey(tag)){
                    if(Regex.IsMatch(word,@"^[A-Z]{3}$"))throw new InvalidDataException(Lang.T("Неизвестный тег после /war. Выбери цель в окне команд.","Unknown tag after /war. Select a country in the command window."));
                    tag=Influence.Mentions(word).FirstOrDefault();
                    if(tag==null)continue;
                }
                if(tag==home)throw new InvalidDataException(Lang.T("Укажи другую страну после /war. Для внутренней войны используй /civilwar.","Enter a different country after /war. Use /civilwar for an internal conflict."));
                if(!request.targets.Contains(tag))request.targets.Add(tag);
            }
            if(request.needsWar&&request.targets.Count==0){
                var named=new HashSet<string>();
                foreach(Match m in Regex.Matches(prompt,@"(?:войн\w* (?:с |против )?|напасть на |вторжение в |attack |war (?:against |with )?)([\p{L}-]+)",RegexOptions.IgnoreCase)){
                    foreach(string t in Influence.Mentions(m.Groups[1].Value))if(t!=home)named.Add(t);
                }
                if(named.Count==1)request.targets.Add(named.First());
            }
            return request;
        }
        // Model proposals are labels only. No raw text can reach executable script.
        internal static void Propose(Plan plan,Focus f,Dictionary<string,object> node){
            object raw;
            if(!node.TryGetValue("Conflict",out raw)||raw==null)return;
            var text=raw as string;
            if(text==null||text.Length>40)return;
            var m=Regex.Match(text.Trim().ToLowerInvariant(),@"^/?(war|civilwar)(?:[ :]+([a-z]+))?$");
            if(!m.Success)return;
            string arg=m.Groups[2].Value;
            if(m.Groups[1].Value=="civilwar"){
                if(arg=="")arg="auto";
                if(Sides.Contains(arg))f.CivilWar=arg;
            }else{
                string tag=arg.ToUpperInvariant();
                if(tag!=plan.Tag&&Countries.All.ContainsKey(tag))f.WarTargets.Add(tag);
            }
        }
        static bool Narrative(Focus f,bool civil){
            string all=f.Name+" "+f.Desc;
            if(Regex.IsMatch(all,@"избеж|избега|предотвра|не допус|без войны|мира с|примирен|не объяв|avoid|prevent|peace with|no war|without war|not declare|avert",RegexOptions.IgnoreCase))return false;
            return Regex.IsMatch(all,civil?@"гражданск\w* войн|мятеж|восстани|вооруж[её]нн\w* раскол|восставш|civil war|armed revolt|uprising|insurrection|mutiny":@"объяв\w* войн|нач\w* войн|нач\w* вторжен|вторжени|поход на|нападени|напасть|перейти границ|открыть фронт|declar(?:e[sd]?|ing) war|declaration of war|invasion|invade|begin hostilities",RegexOptions.IgnoreCase);
        }
        static int Best(Plan p,List<Spot> graph,bool civil,string tag){
            int end=graph==null?p.N()-1:graph.FindLastIndex(a=>a.Group==0);
            int preferred=civil?0:p.Paths>0?1:2;
            var exclusive=new HashSet<int>();
            if(graph!=null)for(int i=0;i<graph.Count;i++)
                if(graph[i].Excludes.Count>0||graph[i].All.Any(exclusive.Contains))exclusive.Add(i);
            int best=0,score=int.MinValue;
            for(int i=0;i<p.Nodes.Count;i++){
                var node=p.Nodes[i];
                int group=graph==null?i/p.N():graph[i].Group;
                int value=(group==preferred?80:group==0?35:0)+(i==end?15:0);
                if(exclusive.Contains(i))value-=140;
                if(Narrative(node,civil))value+=50;
                if(!civil&&tag!=null&&Influence.Mentions(node.Name+" "+node.Desc).Contains(tag))value+=30;
                if(node.WarTargets.Count>0||!String.IsNullOrEmpty(node.CivilWar))value-=240;
                if(graph!=null&&graph[i].All.Count+graph[i].Any.Count==0)value-=20;
                if(value>=score){best=i;score=value;}
            }
            return best;
        }
        static void Declare(Plan p,List<Spot> graph,string tag){
            if(p.Nodes.Any(n=>n.WarTargets.Contains(tag)))return;
            int k=Best(p,graph,false,tag);
            var f=p.Nodes[k];
            f.WarTargets.Add(tag);
            if(!Narrative(f,false)){
                string name=(p.English?"Declaration of war · ":"Объявление войны · ")+tag;
                if(!p.Nodes.Any(item=>item.Name==name))f.Name=name;
                f.Desc=(p.English?"Diplomatic talks have failed. The government has ordered the start of hostilities against ":"Дипломатические переговоры исчерпаны. Правительство отдаёт приказ о начале боевых действий. Цель - ")+tag+".";
                f.Icon=null;
            }
        }
        public static void Apply(Plan p,string prompt){
            var r=Read(prompt,p.Tag);
            bool civil=false;
            var seen=new HashSet<string>();
            bool peace=Regex.IsMatch(prompt??"",@"без (?:каких-либо )?(?:войн|гражданск)|избежать войны|мирны[йм] пут|no (?:civil )?war|peaceful|without (?:a )?(?:civil )?war|avoid (?:a )?(?:civil )?war",RegexOptions.IgnoreCase);
            foreach(var f in p.Nodes){
                if(!String.IsNullOrEmpty(f.CivilWar)){
                    if(civil||(r.side==null&&(peace||!Narrative(f,true))))f.CivilWar=null;
                    else{
                        if(r.side!=null&&r.side!="auto")f.CivilWar=r.side;
                        civil=true;
                    }
                }
                f.WarTargets.RemoveAll(t=>
                    (r.targets.Count>0&&!r.targets.Contains(t))||
                    (!r.needsWar&&(peace||!Narrative(f,false)))||
                    (r.needsWar&&r.targets.Count==0&&seen.Count>0)||!seen.Add(t));
            }
            if(r.side==null&&!r.needsWar)return;
            var graph=p.LayoutInfo();
            if(r.side!=null&&!civil){
                var f=p.Nodes[Best(p,graph,true,null)];
                f.CivilWar=r.side;
                if(!Narrative(f,true)){
                    string name=(p.English?"Civil war breaks out":"Начало гражданской войны");
                    if(!p.Nodes.Any(item=>item.Name==name))f.Name=name;
                    f.Desc=(p.English?"Several garrisons refuse to obey the capital. As the government rallies loyal regiments, rebels seize supply depots and railway junctions.":"Часть гарнизонов отказалась подчиниться столице. Пока правительство собирает верные полки, мятежники берут под контроль склады и железнодорожные узлы.");
                    f.Icon=null;
                }
            }
            foreach(string tag in r.targets)Declare(p,graph,tag);
            p.NeedsWarTarget=r.needsWar&&!p.Nodes.Any(f=>f.WarTargets.Count!=0);
            if(r.side!=null&&r.needsWar&&graph!=null){
                // If a provider picked opposite routes, keep both requested conflicts reachable.
                var locked=new HashSet<int>();
                for(int i=0;i<graph.Count;i++)
                    if(graph[i].Excludes.Count>0||graph[i].All.Any(locked.Contains))locked.Add(i);
                if(locked.Any(i=>!String.IsNullOrEmpty(p.Nodes[i].CivilWar))){
                    var retry=locked.SelectMany(i=>p.Nodes[i].WarTargets).ToArray();
                    foreach(int i in locked)p.Nodes[i].WarTargets.Clear();
                    foreach(var tag in retry)Declare(p,graph,tag);
                }
            }
        }
        public static void Resolve(Plan p,string tag){
            if(String.IsNullOrEmpty(tag)||p.Tag==tag||!Countries.All.ContainsKey(tag))throw new InvalidDataException(Lang.T("Для /war выбери другую страну.","Choose a different country for /war."));
            Declare(p,p.LayoutInfo(),tag);p.NeedsWarTarget=false;
        }
        public static void Ready(Plan p){
            if(p.NeedsWarTarget)throw new InvalidDataException(Lang.T("Для /war ещё нужно выбрать цель. Укажи страну в редакторе фокуса.","Choose a target for /war in the focus editor."));
        }
        public static string Describe(Focus f){
            var info=new List<string>();
            if(!string.IsNullOrEmpty(f.CivilWar))info.Add(Lang.T("Гражданская война","Civil war")+(f.CivilWar=="auto"?"":" · "+Plan.Regimes[f.CivilWar]));
            if(f.WarTargets!=null&&f.WarTargets.Count>0)info.Add(Lang.T("Объявление войны · ","Declaration of war · ")+String.Join(", ",f.WarTargets));
            return String.Join("   /   ",info);
        }
        public static string Summary(Plan p){
            if(p==null)return "";
            var list=p.Nodes.Select((f,i)=>new{focus=f,num=i+1,text=Describe(f)}).Where(x=>x.text!="").ToArray();
            string value=String.Join("\n",list.Take(6).Select(x=>Lang.T("№ ","#")+x.num+" '"+x.focus.Name+"' - "+x.text));
            if(list.Length>6)value+=Lang.T("\nЕщё фокусов с конфликтами - ","\nAdditional focuses with conflicts - ")+(list.Length-6)+".";
            return (p.NeedsWarTarget?Lang.T("Для /war ещё не выбрана цель.\n","No target selected yet for /war.\n"):"")+value;
        }
    }
}
