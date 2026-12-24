using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Forge {
    // All tokens written to HOI4 come from the installed country list, a fixed
    // ideology group or a bounded integer. No model or prompt text becomes script.
    internal sealed class Influence {
        public string Target, Ideology;
        public int Points;
        internal static readonly string[] Groups={"auto","communism","democratic","neutrality","fascism"};
        internal static string[] Captions{get{return new[]{Lang.T("Как у моей страны","Same as my country"),Lang.T("Коммунизм","Communism"),Lang.T("Демократия","Democracy"),Lang.T("Нейтралитет","Non-aligned"),Lang.T("Фашизм","Fascism")};}}
        static void ValidateOne(Plan plan,Influence item){
            if(item==null || item.Target==null || !Regex.IsMatch(item.Target,@"\A[A-Z]{3}\z") ||
                item.Target==plan.Tag || !Countries.All.ContainsKey(item.Target))
                throw new InvalidDataException(Lang.T("Для влияния выберите другую страну из списка.","Select another country from the list to influence it."));
            if(!Groups.Contains(item.Ideology))throw new InvalidDataException(Lang.T("Неизвестная идеология для влияния за рубежом.","Unknown ideology for foreign influence."));
            if(item.Points<1 || item.Points>50)throw new InvalidDataException(Lang.T("Введите от 1 до 50 ед. популярности.","Enter 1-50 points of popularity."));
        }
        internal static void Validate(Plan plan,Focus focus){
            if(focus.Influences==null || focus.Influences.Count==0)return;
            var seen=new HashSet<string>();
            foreach(var item in focus.Influences){
                ValidateOne(plan,item);
                if(!seen.Add(item.Target))throw new InvalidDataException(Lang.T("Для каждой страны можно указать одно изменение популярности на фокус.","Each focus can change popularity once per target country."));
            }
        }
        static string Change(Influence item,string ideology){
            return item.Target+" = { add_popularity = { ideology = "+ideology+" popularity = "+
                (item.Points/100m).ToString("0.00",CultureInfo.InvariantCulture)+" } }";
        }
        internal static string Script(Plan plan,Focus focus){
            if(focus.Influences==null || focus.Influences.Count==0)return "";
            Validate(plan,focus);
            var effects=new List<string>();
            foreach(var item in focus.Influences){
                var effect=new StringBuilder("if = {\n    limit = { country_exists = "+item.Target+" }\n");
                // Test the acting country's government before entering the target scope.
                // This also works for paths which retain the starting government.
                if(item.Ideology=="auto"){
                    foreach(string ideology in Groups.Skip(1))
                        effect.Append("    if = { limit = { has_government = "+ideology+" } "+Change(item,ideology)+" }\n");
                }else effect.Append("    "+Change(item,item.Ideology)+"\n");
                effects.Add(effect.Append("}").ToString());
            }
            return string.Join("\n",effects);
        }
        internal static string Availability(Plan plan,Focus focus,int group,int politicalEndIndex){
            if(plan.Paths==0 || group!=1 || focus.Influences==null || !focus.Influences.Any(a=>a.Ideology=="auto"))return "";
            if(plan.Shape==1)return "available = { "+Transitions.Gate(plan)+" }";
            return "available = { has_completed_focus = FF_"+plan.Tag+"_"+(politicalEndIndex+1).ToString("D2",CultureInfo.InvariantCulture)+" }";
        }
        static string Detail(Influence item){
            return (item.Ideology=="auto"?Lang.T("наша идеология","our ideology"):Plan.Regimes[item.Ideology])+" +"+item.Points+Lang.T(" ед."," pts");
        }
        internal static string Describe(Focus focus){
            if(focus.Influences==null || focus.Influences.Count==0)return "";
            return string.Join("  ·  ",focus.Influences.GroupBy(Detail).Select(group=>string.Join(", ",group.Select(a=>a.Target))+" - "+group.Key));
        }

        // Match whole country names (including common Russian inflections), not
        // arbitrary substrings or English words that happen to be three letters.
        static IEnumerable<string> Forms(string label){
            string name=label.Trim().ToLowerInvariant().Replace('ё','е');
            yield return name;
            if(name.Length<=3)yield break;
            string stem=name.Substring(0,name.Length-1);
            if(name.EndsWith("ия") || name.EndsWith("ья")){
                foreach(string ending in new[]{"ю","и","ей","е"})yield return stem+ending;
            }else if(name.EndsWith("а")){
                foreach(string ending in new[]{"у","е","ой","ы","и"})yield return stem+ending;
            }else if(name.EndsWith("ь") || name.EndsWith("й")){
                foreach(string ending in new[]{"ю","е","я","и","ем"})yield return stem+ending;
            }else if(Regex.IsMatch(name,@"[бвгджзклмнпрстфхцчшщ]$")){
                foreach(string ending in new[]{"а","у","е","ом"})yield return name+ending;
            }else if(name.EndsWith("ы")){
                foreach(string ending in new[]{"ах","ами","ов","ам"})yield return stem+ending;
            }
        }
        static Dictionary<string,string> MakeNames(){
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(string tag in Countries.All.Keys){
                foreach(string label in CountrySearch.Aliases(tag).Concat(new[]{Countries.All[tag]})){
                    if(string.IsNullOrWhiteSpace(label))continue;
                    foreach(string name in Forms(label)){
                        if(name.Length>1 && name.Length<=70 && !map.ContainsKey(name))map[name]=tag;
                    }
                }
            }
            foreach(var pair in new Dictionary<string,string>{
                {"british","ENG"},{"english","ENG"},{"french","FRA"},{"german","GER"},{"third reich","GER"},{"soviet","SOV"},
                {"american","USA"},{"japanese","JAP"},{"italian","ITA"},{"polish","POL"},{"spanish","SPR"},{"chinese","CHI"},
                {"turkish","TUR"},{"canadian","CAN"},{"finnish","FIN"},{"netherlands","HOL"},{"india","RAJ"}
            })map[pair.Key]=pair.Value;
            foreach(string name in new[]{"Британия","Англия","Британская империя","Great Britain","Britain","United Kingdom","UK"})
                foreach(string form in Forms(name))map[form]="ENG";
            foreach(string name in new[]{"Америка","Соединенные Штаты","United States"})
                foreach(string form in Forms(name))map[form]="USA";
            foreach(string name in new[]{"Россия","Советский Союз","Советского Союза","Советском Союзе","Советскому Союзу","СССР","Советы","USSR"})
                foreach(string form in Forms(name))map[form]="SOV";
            foreach(string name in new[]{"Рейх","Третий Рейх","Третьем рейхе","Третьего рейха"})
                foreach(string form in Forms(name))map[form]="GER";
            foreach(string tag in new[]{"USA","GER","ENG","FRA","SOV","ITA","POL","JAP","CHI","PRC","SPR"})
                map[tag.ToLowerInvariant()]=tag;
            var adjectives=new Dictionary<string,string>{
                {"британск","ENG"},{"английск","ENG"},{"французск","FRA"},{"германск","GER"},{"немецк","GER"},
                {"советск","SOV"},{"американск","USA"},{"японск","JAP"},{"итальянск","ITA"},{"польск","POL"},
                {"испанск","SPR"},{"китайск","CHI"},{"турецк","TUR"},{"канадск","CAN"},{"финск","FIN"}
            };
            foreach(var pair in adjectives)
                foreach(string suffix in new[]{"ая","ое","ий","ие","их","им","ими","ую","ом","ой","ого","ому"})
                    map[pair.Key+suffix]=pair.Value;
            return map;
        }
        static readonly Lazy<Dictionary<string,string>> Names=new Lazy<Dictionary<string,string>>(MakeNames);
        internal static IEnumerable<string> Mentions(string text){
            var words=Regex.Matches(text??"",@"\p{L}+(?:-\p{L}+)*|[^\s]").Cast<Match>().Select(m=>m.Value).ToArray();
            for(int i=0;i<words.Length;i++){
                for(int len=Math.Min(5,words.Length-i);len>0;len--){
                    string tag;
                    if(len==1 && Countries.All.ContainsKey(words[i]))tag=words[i];
                    else if(!Names.Value.TryGetValue(string.Join(" ",words,i,len).ToLowerInvariant().Replace('ё','е'),out tag))continue;
                    yield return tag;
                    i+=len-1;
                    break;
                }
            }
        }
        const string Goals=@"\b(?:коммунист|коммуниз|социалис|социализ|демократ|фашис|фашиз|нацис|нациз|нейтрал|анарх|идеолог|революци|большеви|левы|communis|socialis|democra|fascis|ideolog|revolution)";
        const string Action=@"\b(?:распростран|продвиг|продви[нж]|экспорт|влия|повлия|поддерж|подним|повыс|повыш|популярност|усили[вт]|усиле|увелич|пропаганд|агитац|агитир|навяз|насажд|внедр|установи|обратит|перевести|сдела[йт]|склон|привести|spread|support|boost|export|influenc|promot|propagand|raise\b|increase\b|popularit)";
        internal static List<string> Detect(string prompt,string homeTag){
            var result=new List<string>();
            if(string.IsNullOrWhiteSpace(prompt))return result;
            foreach(string phrase in Regex.Split(prompt,@"[.!?;\r\n]+|(?:,\s*|\s+)(?:но|затем|потом|кроме|зато|а также|а с|except|but|then)\b",RegexOptions.IgnoreCase)){
                var action=Regex.Match(phrase,Action,RegexOptions.IgnoreCase);
                if(!action.Success || !Regex.IsMatch(phrase,Goals,RegexOptions.IgnoreCase))continue;
                if(Regex.IsMatch(phrase.Substring(0,action.Index),@"\b(?:не|без|никакого|not|don't|no)\s*(?:\w+\s+)?$",RegexOptions.IgnoreCase))continue;
                var area=Regex.Split(phrase.Substring(action.Index),@"\b(?:войн|воев|вою|захват|завоев|напад|напаст|оккуп|аннекс|торгов|атако|интервенц|вторже|союз с|кроме|исключ|war\b|invad|attack|conquer|except)",RegexOptions.IgnoreCase)[0];
                var tags=Mentions(area).Where(t=>t!=homeTag).ToList();
                if(tags.Count==0 && action.Index>0)tags=Mentions(phrase.Substring(0,action.Index)).Where(t=>t!=homeTag).ToList();
                foreach(string tag in tags)
                    if(!result.Contains(tag))result.Add(tag);
            }
            return result;
        }

        internal static int Assign(Plan plan,IEnumerable<string> tags,string ideology,int points){
            var requested=tags.Distinct().Where(t=>t!=plan.Tag).ToList();
            if(requested.Count==0)return 0;
            foreach(string tag in requested)ValidateOne(plan,new Influence{Target=tag,Ideology=ideology,Points=points});
            var graph=plan.LayoutInfo();
            int last=graph==null?plan.N()-1:graph.FindLastIndex(s=>s.Group==0);
            var candidates=new List<int>();
            if(plan.Paths>0){
                // Assign only to shared routes. OR merges reunite the competing
                // diplomatic strategies, while their exclusive prerequisites do not.
                var privatePath=new HashSet<int>();
                for(int i=0;i<graph.Count;i++){
                    if(graph[i].Group!=1)continue;
                    var spot=graph[i];
                    if(spot.Excludes.Count>0 || spot.All.Any(privatePath.Contains))privatePath.Add(i);
                    else if(spot.All.Count+spot.Any.Count>0)candidates.Add(i);
                }
            }
            // New trees may end with competing paths instead of a common
            // finale. Never give the reward only to the last path in file order.
            List<int> everyChoice=null;
            if(plan.Shape==1 && candidates.Count==0){
                if(plan.Paths==0)candidates.Add(Transitions.Index(plan));
                else{
                    int root=graph.FindIndex(s=>s.Group==1 && s.Excludes.Count==0 && s.All.Count+s.Any.Count==0);
                    if(root>=0)candidates.Add(root);
                    else everyChoice=Layout.Choices(graph);
                }
            }
            if(candidates.Count==0 && everyChoice==null)candidates.Add(last);
            var assigned=new HashSet<string>(plan.Nodes.Where(n=>n.Influences!=null).SelectMany(n=>n.Influences).Select(a=>a.Target));
            var scores=candidates.ToDictionary(i=>i,i=>Mentions(plan.Nodes[i].Name+" "+plan.Nodes[i].Desc).Distinct().ToList());
            int count=0;
            foreach(string target in requested){
                if(!assigned.Add(target))continue;
                if(everyChoice!=null){
                    foreach(int k in everyChoice){
                        var node=plan.Nodes[k];
                        if(node.Influences==null)node.Influences=new List<Influence>();
                        node.Influences.Add(new Influence{Target=target,Ideology=ideology,Points=points});
                    }
                    count++;
                    continue;
                }
                int index=candidates.OrderByDescending(i=>scores[i].Contains(target)?2:scores[i].Count==0?1:0)
                    .ThenBy(i=>plan.Nodes[i].Influences==null?0:plan.Nodes[i].Influences.Count)
                    .ThenByDescending(i=>Regex.IsMatch(plan.Nodes[i].Name+" "+plan.Nodes[i].Desc,@"солидар|агитац|идеолог|пропаганд|профсоюз|влияни|поддерж|партии|solidarity|ideolog|propaganda|trade union|influence|support|party",RegexOptions.IgnoreCase)).First();
                var f=plan.Nodes[index];
                if(f.Influences==null)f.Influences=new List<Influence>();
                f.Influences.Add(new Influence{Target=target,Ideology=ideology,Points=points});
                count++;
            }
            return count;
        }
    }

    internal sealed class InfluenceDialog:PaintedDialog {
        public InfluenceDialog(Plan plan,List<Influence> draft){
            Text=Lang.T("Влияние за рубежом","Foreign influence");
            FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterParent;
            MaximizeBox=MinimizeBox=false; AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(650,472); BackColor=Theme.Panel; ForeColor=Theme.Ink; Font=Theme.F(14);
            var items=new List<Influence>(draft);
            var tags=Countries.All.Keys.Where(t=>t!=plan.Tag).OrderBy(t=>CountrySearch.LabelFor(t),StringComparer.CurrentCultureIgnoreCase).ToArray();
            Theme.Label(this,Lang.T("Влияние за рубежом","Foreign influence"),22,13,606,32,20,true).TextAlign=ContentAlignment.MiddleCenter;
            Theme.Label(this,Lang.T("После завершения фокуса изменится популярность идеологии в указанных странах.","Completing this focus increases support for the chosen ideology in each listed country."),23,52,608,24,14,false,Theme.Soft);
            Theme.Label(this,Lang.T("Страна","Country"),22,90,244,24,14,true);
            Theme.Label(this,Lang.T("Идеология","Ideology"),284,90,213,24,14,true);
            Theme.Label(this,Lang.T("Рост, ед.","Gain, pts"),526,90,98,24,14,true);
            var country=new CountrySearch(this,tags,22,119,252);
            var ideology=Theme.List(this,Influence.Captions,284,119,231);
            var points=Theme.Input(this,"10",526,119,100,35);
            points.MaxLength=2;
            var hint=Theme.Label(this,Lang.T("От 1 до 50 ед. Выберите строку, чтобы изменить её.","Enter 1-50 points. Select a row to edit it."),22,161,447,38,13,false,Theme.Soft);
            var add=Theme.Button(this,Lang.T("Добавить","Add"),474,161,152,38);
            var panel=new MetalPanel("field");panel.SetBounds(22,210,604,132);Controls.Add(panel);
            var list=new ListBox{BackColor=Theme.Block,ForeColor=Theme.Ink,Font=Theme.F(15),BorderStyle=BorderStyle.None,IntegralHeight=false,HorizontalScrollbar=true};
            list.SetBounds(10,9,584,114);panel.Controls.Add(list);
            var empty=Theme.Label(panel,Lang.T("Пока нет стран. Введите название или тег и нажмите 'Добавить'.","No countries yet. Enter a name or tag and click Add."),9,44,586,38,14,false,Theme.Sub);
            empty.TextAlign=ContentAlignment.MiddleCenter;empty.BringToFront();
            Theme.Label(this,Lang.T("'Как у моей страны' использует идеологию у власти в момент награды.\nВо внешней политике такой фокус требует определить политический курс страны.","Same as my country uses the ruling ideology at the time of the reward.\nForeign policy focuses with this setting require a domestic political outcome."),22,348,610,47,13,false,Theme.Gold);
            var remove=Theme.Button(this,Lang.T("Убрать страну","Remove country"),22,407,174,42);
            var cancel=Theme.Button(this,Lang.T("Отмена","Cancel"),343,407,120,42);
            var apply=Theme.Button(this,Lang.T("Применить","Apply"),473,407,153,42,true);
            cancel.DialogResult=DialogResult.Cancel; CancelButton=cancel;
            bool updating=false,changed=false;
            Action refresh=delegate{
                updating=true;
                list.Items.Clear();
                foreach(var item in items)list.Items.Add(CountrySearch.LabelFor(item.Target)+"   ·   "+Influence.Captions[Array.IndexOf(Influence.Groups,item.Ideology)]+"   +"+item.Points+Lang.T(" ед."," pts"));
                empty.Visible=items.Count==0;
                remove.Enabled=false;
                country.SelectedIndex=-1;
                add.Text=Lang.T("Добавить","Add");
                updating=changed=false;
            };
            list.SelectedIndexChanged+=delegate{
                if(updating)return;
                remove.Enabled=list.SelectedIndex>=0;
                if(!remove.Enabled)return;
                var entry=items[list.SelectedIndex];
                updating=true;
                country.SelectedIndex=Array.IndexOf(tags,entry.Target);
                points.Text=entry.Points.ToString(CultureInfo.InvariantCulture);
                ideology.SelectedIndex=Array.IndexOf(Influence.Groups,entry.Ideology);
                add.Text=Lang.T("Обновить","Update");
                updating=changed=false;
            };
            country.SelectedIndexChanged+=delegate{
                if(updating)return;
                changed=true;
                add.Text=items.Any(a=>a.Target==country.SelectedTag)?Lang.T("Обновить","Update"):Lang.T("Добавить","Add");
            };
            points.TextChanged+=delegate{if(!updating)changed=true;};
            ideology.SelectedIndexChanged+=delegate{if(!updating)changed=true;};
            Func<bool> commit=delegate{
                int value;
                if(country.SelectedIndex<0){
                    hint.Text=Lang.T("Выберите страну из списка.","Select a country from the list.");hint.ForeColor=Theme.Gold;return false;
                }
                if(!int.TryParse(points.Text,out value) || value<1 || value>50){
                    hint.Text=Lang.T("Введите целое число от 1 до 50.","Enter a whole number from 1 to 50.");hint.ForeColor=Theme.Gold;return false;
                }
                var item=new Influence{Target=country.SelectedTag,Ideology=Influence.Groups[ideology.SelectedIndex],Points=value};
                int current=items.FindIndex(a=>a.Target==item.Target);
                if(current<0)items.Add(item);
                else items[current]=item;
                hint.Text=Lang.Country(item.Target)+"   ·   +"+value+Lang.T(" ед.    Добавьте ещё страну или примените."," pts    Add another country or apply.");hint.ForeColor=Theme.Mint;
                refresh();return true;
            };
            add.Click+=delegate{commit();};
            remove.Click+=delegate{
                if(list.SelectedIndex<0)return;
                items.RemoveAt(list.SelectedIndex);
                hint.Text=Lang.T("Изменения вступят в силу после сохранения фокуса.","Save the focus to keep your changes.");hint.ForeColor=Theme.Soft;
                refresh();
            };
            apply.Click+=delegate{
                if(changed && !commit())return;
                draft.Clear();draft.AddRange(items);DialogResult=DialogResult.OK;
            };
            refresh();
        }
    }
}
