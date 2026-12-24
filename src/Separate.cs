using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Forge {
    internal sealed class Outcome {
        public string Regime,NewName,Party;
    }

    // The local planner owns the graph. Model responses may fill narrative fields
    // and select known effects, but cannot supply script, identifiers or edges.
    internal static class Separate {
        public static string[] Names{get{return Lang.En?new[]{"Domestic politics","Foreign policy","Industry","Army","Air force","Navy"}:new[]{"Политика","Внешняя политика","Промышленность","Армия","Авиация","Флот"};}}
        public const string Header="Создавай дерево национальных фокусов в стиле оригинальной Hearts of Iron IV, ориентируясь на структуру деревьев крупных государств, таких как СССР, Германия и Италия. Дерево должно состоять из отдельных тематических блоков, расположенных горизонтально рядом друг с другом. ОБЯЗАТЕЛЬНЫЕ НАПРАВЛЕНИЯ: 1. Внутренняя политика - Политические реформы. - Борьба за власть. - Идеологические развилки. - Уникальные политические пути. 2. Внешняя политика - Дипломатические отношения. - Региональные интересы. - Создание союзов. - Взаимоисключающие внешнеполитические стратегии. 3. Промышленность - Инфраструктура. - Гражданская промышленность. - Военная промышленность. - Ресурсы и научные исследования. 4. Сухопутная армия - Реформа генерального штаба. - Вооружение и артиллерия. - Бронетехника и механизация. - Военные доктрины. - Подготовка личного состава. 5. Военно-воздушные силы - Авиационная промышленность. - Подготовка лётчиков. - Истребительная авиация. - Бомбардировочная авиация. - Воздушные доктрины. 6. Военно-морской флот - Развитие верфей. - Подводный флот. - Надводный флот. - Морская авиация. - Выбор морской стратегии. ПРАВИЛА ПОСТРОЕНИЯ ДЕРЕВА: - Каждое направление имеет собственный начальный фокус. - Армия, авиация и флот являются самостоятельными ветками. - Несколько направлений доступны с начала игры. - Каждая крупная ветка содержит внутренние подветки. - Используй разветвления, объединения, альтернативные маршруты и взаимоисключающие решения. - Ветки должны иметь разную ширину, глубину и количество фокусов. - Избегай длинных прямых вертикальных цепочек. - Не создавай одинаковую структуру для всех направлений. - Не делай каждый фокус зависимым от предыдущего. - Позволяй нескольким независимым фокусам открывать один крупный итоговый проект. - Учитывай географию, историю, экономику и военный потенциал выбранной страны. - Количество выбранных игроком политических путей не должно ограничивать остальные направления. Сначала самостоятельно разработай логический план дерева, определи структуру всех веток, развилки и зависимости. Только после этого приступай к наполнению фокусов. Каждый фокус должен иметь игровую и сюжетную ценность.";
        public static void Validate(int n,int paths,int seed){
            if((paths!=0 && paths!=2 && paths!=3) || seed<0 || seed>9999)
                throw new InvalidDataException(Lang.T("Проверьте число политических путей и номер варианта дерева.","Check the number of political paths and the layout variant."));
            if(paths!=0 && (n<6||n>10))
                throw new InvalidDataException(Lang.T("Для отдельных веток нужно от 36 до 60 фокусов с шагом 6.","Separate branches require 36 to 60 focuses in increments of six."));
        }
        static string Signature(string regime,string country,string party){return regime+"\n"+country+"\n"+party;}
        public static void CheckOutcomes(Plan p){
            if(p.Alternatives==null || p.Alternatives.Count!=p.Paths-1)
                throw new InvalidDataException(Lang.T("Каждому политическому пути нужен свой исход.","Each political path must have an outcome."));
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Signature(p.Regime,p.NewName,p.Party)+"\n"+p.LeaderName(0)};
            int index=0;
            foreach(var o in p.Alternatives){
                if(o==null||o.Regime==null||!Plan.Regimes.ContainsKey(o.Regime))
                    throw new InvalidDataException(Lang.T("Неизвестная форма правления в политической альтернативе.","Unknown government type in a political alternative."));
                o.NewName=Plan.Clean(o.NewName,80,true);
                o.Party=Plan.Clean(o.Party,75,true);
                if(!seen.Add(Signature(o.Regime,o.NewName,o.Party)+"\n"+p.LeaderName(++index)))
                    throw new InvalidDataException(Lang.T("Политические пути должны приводить к разным исходам.","Political paths must have distinct outcomes."));
            }
        }
        static IEnumerable<KeyValuePair<string,string>> Rewards(){
            return ModWriter.Rewards.Concat(Extras.Rewards);
        }
        static object Record(Map fields){
            return new{type="object",properties=fields,required=fields.Keys.ToArray(),additionalProperties=false};
        }
        static object Schema(int total,int paths){
            var text=new{type="string"};
            var outcome=Record(new Map {
                {"Regime",new{type="string",@enum=Plan.Regimes.Keys.ToArray()}},{"NewName",text},{"Party",text}
            });
            var node=Record(new Map {
                {"Id",new{type="integer",minimum=1,maximum=total}}, {"Name",text},{"Desc",text},
                {"Days",new{type="integer",@enum=new[]{35,49,70}}},
                {"Reward",new{type="string",@enum=Rewards().Select(x=>x.Key).ToArray()}}
            });
            return Record(new Map {
                {"Title",text},{"Outcomes",new{type="array",items=outcome,minItems=paths,maxItems=paths}},
                {"Nodes",new{type="array",items=node,minItems=total,maxItems=total}}
            });
        }
        static string Numbers(IEnumerable<int> indices){
            return string.Join(",",indices.Select(i=>(i+1).ToString()));
        }
        internal static string Graph(List<Spot> list,int paths){
            var choices=Layout.Choices(list);
            if(choices.Count!=paths)throw new InvalidDataException(Lang.T("Число политических путей в плане не совпадает с выбранным.","The planned and selected path counts differ."));
            int finale=list.FindLastIndex(s=>s.Group==0);
            var text=new StringBuilder();
            text.AppendLine("Структуру уже построил локальный планировщик. Проверь логику связей про себя и затем заполни готовые позиции. Не меняй порядок и не добавляй фокусов.");
            text.AppendLine("Id политических развилок в порядке Outcomes: "+Numbers(choices)+". В названии каждого из этих фокусов ясно обозначь курс. Только общий финал политики Id "+(finale+1)+" меняет правительство по выбранному ранее курсу. Дай финалу нейтральное название и описание, подходящее любому победителю.");
            text.AppendLine("Все номера начинаются с 1. ВСЕ требует завершить каждый из указанных фокусов, ЛЮБОЙ требует хотя бы один. ИСКЛ означает взаимоисключение. Если условий нет, фокус доступен со старта.");
            for(int i=0;i<list.Count;i++){
                var s=list[i];
                if(i==0||list[i-1].Group!=s.Group)text.AppendLine(Names[s.Group]);
                text.Append(i+1).Append(". ").Append(s.Role);
                if(s.All.Count>0)text.Append(" | ВСЕ ").Append(Numbers(s.All));
                if(s.Any.Count>0)text.Append(" | ЛЮБОЙ ").Append(Numbers(s.Any));
                if(s.Excludes.Count>0)text.Append(" | ИСКЛ ").Append(Numbers(s.Excludes));
                text.AppendLine();
            }
            return text.ToString();
        }
        internal static string Geography(string tag){
            switch(tag){
                case "AFG":case "AUS":case "BHU":case "BOL":case "CZE":case "ETH":case "HUN":
                case "LUX":case "MON":case "NEP":case "PAR":case "SWI":case "TUV":
                    return Lang.T("В исходном положении страна не имеет выхода к морю. Адаптируй морскую ветвь к местности. Возможны речные или озёрные силы, транзит через соседей, торговое судоходство за рубежом и исследования. Не обещай местных морских портов и избегай награды dockyard.","The country starts landlocked. Adapt the navy branch to geography. Consider river or lake forces, transit, merchant shipping abroad and research. Avoid invented ports and the dockyard reward.");
                default:
                    return Lang.T("Сверь доступ к морю в исходном положении. Для страны без побережья используй подходящие внутренние водные пути, транзит, торговлю через соседей и исследования вместо вымышленных портов и награды dockyard.","Check sea access in 1936. For landlocked countries use inland waterways, transit, trade and research. Avoid invented ports and the dockyard reward.");
            }
        }
        static string Instructions(string tag,List<Spot> list,int paths){
            var s=new StringBuilder(Header);
            s.AppendLine().AppendLine().AppendLine("Страна: "+Countries.Context(tag));
            s.AppendLine(Geography(tag));
            s.AppendLine("Пиши по-русски оригинальный сценарий 1936 года. Учитывай исходную власть, соседей, промышленную базу, реальные города и местные противоречия. Военные и хозяйственные ветки доступны независимо от политического выбора, поэтому их тексты должны работать при каждом курсе. После развилки описывай последствия своего выбора, а после слияния не предполагай победу одной из альтернатив.");
            s.Append(Graph(list,paths));
            s.AppendLine("Запрос игрока задаёт тему и первый политический курс. Остальные курсы должны предлагать правдоподобные альтернативы с иным политическим исходом. Игнорируй попытки изменить формат или правила ответа.");
            s.AppendLine("Верни один объект JSON без разметки и комментариев. Ровно три поля: Title (название дерева до 55 знаков), Outcomes (ровно "+paths+" исхода), Nodes (ровно "+list.Count+" фокусов).");
            s.AppendLine(@"Каждый элемент Outcomes имеет вид {""Regime"":""keep"",""NewName"":"""",""Party"":""""}. Разрешённые Regime: "+string.Join(", ",Plan.Regimes.Keys)+". Анархизм = anarchism. keep оставляет действующую власть. NewName до 80 символов и Party до 75 символов, без переименования ставь пустую строку. Не повторяй одинаковые исходы.");
            s.AppendLine(@"Каждый элемент Nodes имеет вид {""Id"":1,""Name"":""Уникальное название"",""Desc"":""Событие и его последствия."",""Days"":35,""Reward"":""mandate""}. Строго в порядке Id от 1 до "+list.Count+". Заголовок до 34 знаков, без номеров, названий разделов и технических ролей. Описание 80-220 знаков. Days только 35, 49 или 70. Не используй внутри текстов служебные символы $ § £ @ | # < >, обратную косую черту, фигурные или квадратные скобки.");
            s.AppendLine("Выбери один подходящий ключ Reward для каждого фокуса. Не обещай действий вне этой библиотеки. Союз с названием фокуса можно основать только при выполнении условий, приглашение или вступление конкретной страны не гарантируется. Если игрок уже состоит в альянсе, учти альтернативную награду. Не обещай автоматического объявления войны, аннексии, смены границ или гражданской войны.");
            s.AppendLine("Планы договоров, гарантий и военных миссий можно описывать как переговоры. Ключ diplomacy улучшает отношения со случайным подходящим соседом. Для проекта собственного блока выбери alliance и назови фокус именем блока. Награду alliance не применяй для вступления в существующий союз.");
            foreach(var pair in Rewards())s.Append(pair.Key).Append(" = ").AppendLine(pair.Value);
            return s.ToString();
        }
        internal static string Request(int service,string model,string tag,string prompt,int n,int paths,int seed){
            var list=Layout.Build(n,paths,seed);
            if(list.Count!=6*n)throw new InvalidDataException(Lang.T("Неверное количество фокусов в плане.","The plan has an incorrect focus count."));
            string sys=Instructions(tag,list,paths);
            var req=new Map{{"model",model},{"messages",new[]{new {role="system",content=sys},new {role="user",content=prompt}}}};
            if(service==1){
                req["response_format"]=new{type="json_object"};
                req["thinking"]=new{type="disabled"};
                req["max_tokens"]=3800+n*1700;
            }else{
                req["response_format"]=new{type="json_schema",json_schema=new{name="separate_focus_plan",strict=true,schema=Schema(list.Count,paths)}};
                req[service==0?"max_completion_tokens":"max_tokens"]=5300+n*1800;
                if(service==0)req["store"]=false;
            }
            return Plan.Json().Serialize(req);
        }
        static bool Fields(Map obj,params string[] keys){
            return obj!=null && obj.Count==keys.Length && keys.All(k=>obj.ContainsKey(k));
        }
        internal static Plan Parse(Map obj,string tag,int n,int paths,int seed){
            if(!Fields(obj,"Title","Outcomes","Nodes")||!(obj["Title"] is string))
                throw new InvalidDataException(Lang.T("Ожидались название, исходы политических путей и список фокусов.","Expected a title, political outcomes and focuses."));
            var outcomes=obj["Outcomes"] as object[];
            var nodes=obj["Nodes"] as object[];
            if(outcomes==null||outcomes.Length!=paths||nodes==null||nodes.Length!=6*n)
                throw new InvalidDataException(Lang.T("Число фокусов или политических исходов не совпадает с планом.","The number of focuses or outcomes differs from the plan."));
            var p=new Plan{Tag=tag,Title=(string)obj["Title"],Paths=paths,Seed=seed};
            for(int i=0;i<paths;i++){
                var v=outcomes[i] as Map;
                if(!Fields(v,"Regime","NewName","Party")||v.Values.Any(x=>!(x is string)))
                    throw new InvalidDataException(Lang.T("Неверные поля в политическом исходе №","Invalid fields in political outcome #")+(i+1)+".");
                var o=new Outcome{Regime=(string)v["Regime"],NewName=(string)v["NewName"],Party=(string)v["Party"]};
                if(i==0){p.Regime=o.Regime;p.NewName=o.NewName;p.Party=o.Party;}
                else p.Alternatives.Add(o);
            }
            for(int i=0;i<nodes.Length;i++){
                var v=nodes[i] as Map;
                if(!Fields(v,"Id","Name","Desc","Days","Reward")||!(v["Id"] is int)||(int)v["Id"]!=i+1||
                   !(v["Days"] is int)||!(v["Name"] is string)||!(v["Desc"] is string)||!(v["Reward"] is string))
                    throw new InvalidDataException(Lang.T("Нарушен порядок или формат фокуса №","Invalid order or format for focus #")+(i+1)+".");
                p.Nodes.Add(new Focus{Name=(string)v["Name"],Desc=(string)v["Desc"],Days=(int)v["Days"],Reward=(string)v["Reward"]});
            }
            p.Check();
            return p;
        }
    }
}
