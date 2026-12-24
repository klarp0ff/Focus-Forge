using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge
{
    // Only fixed templates emit script. Model-provided prose goes to localisation.
    internal static class ModWriter
    {
        public static readonly Dictionary<string, string> Rewards =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> Icons = new Dictionary<string, string>();
        internal static string PreviewIcon(Focus node) { return "interface/goals/" + IconPicker.Pick(node); }
        internal static string DefaultIcon(string key){return (Icons.ContainsKey(key)?Icons[key]:Extras.Icons[key]).Substring(4);}
        static readonly Dictionary<string,string> EnglishRewards=new Dictionary<string,string>{
            {"crisis","Stability -5%, political power +50"},{"strike","Stability -3%, war support +5%"},{"rally","Stability +3%, political power +35"},
            {"mandate","Political power +75"},{"unity","Stability +6%"},{"resolve","War support +7%"},{"reform","Stability +4%, war support +3%"},
            {"volunteers","Manpower +10,000"},{"mobilize","Manpower +5,000, army XP +10"},{"army","Army XP +25"},
            {"civilian","1 civilian factory or +50 political power"},{"military","1 military factory or +50 political power"},
            {"aviation","Air XP +25"},{"pilots","Air XP +15, war support +2%"},{"airbase","2 air base levels or +15 air XP"},
            {"navy","Navy XP +25"},{"crews","Navy XP +15, war support +2%"},{"dockyard","1 dockyard or +15 navy XP"},
            {"alliance","Form a faction named after the focus or gain 50 political power"},
            {"diplomacy","One peaceful neighbor gains +25 opinion for 24 months or gain 35 political power"},
            {"infrastructure","1 infrastructure level or +50 political power"},{"steel","6 steel in a core state or +35 political power"}
        };
        internal static string RewardText(string key){
            if(!Lang.En)return Rewards.ContainsKey(key)?Rewards[key]:Extras.Rewards[key];
            return EnglishRewards.ContainsKey(key)?EnglishRewards[key]:"Research +50% x1, "+key.Replace('_',' ');
        }
        private static readonly Dictionary<string, string> Filters = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> Scripts = new Dictionary<string, string>();
        private static readonly string[] Parties = { "neutrality", "democratic", "communism", "fascism" };
        private static readonly Encoding Plain = new UTF8Encoding(false, true);
        private static readonly Encoding Bom = new UTF8Encoding(true, true);

        static ModWriter()
        {
            Register("crisis", "Стабильность −5%, политвласть +50", "dangerous_deal", "STABILITY", "add_stability = -0.05\nadd_political_power = 50");
            Register("strike", "Стабильность −3%, поддержка войны +5%", "forceful_treaty", "WAR_SUPPORT", "add_stability = -0.03\nadd_war_support = 0.05");
            Register("rally", "Стабильность +3%, политвласть +35", "propaganda", "STABILITY", "add_stability = 0.03\nadd_political_power = 35");
            Register("mandate", "Политическая власть +75", "political_pressure", "POLITICAL", "add_political_power = 75");
            Register("unity", "Стабильность +6%", "national_unity", "STABILITY", "add_stability = 0.06");
            Register("resolve", "Поддержка войны +7%", "defence", "WAR_SUPPORT", "add_war_support = 0.07");
            Register("reform", "Стабильность +4%, поддержка войны +3%", "neutrality_focus", "STABILITY", "add_stability = 0.04\nadd_war_support = 0.03");
            Register("volunteers", "Людские ресурсы +10 000", "allies_build_infantry", "MANPOWER", "add_manpower = 10000");
            Register("mobilize", "Людские ресурсы +5 000, опыт армии +10", "special_forces", "MANPOWER", "add_manpower = 5000\narmy_experience = 10");
            Register("army", "Опыт армии +25", "army_doctrines", "ARMY_XP", "army_experience = 25");
            Research("infantry", "пехотное оружие", "small_arms", "infantry_weapons");
            Research("artillery", "артиллерия", "army_artillery", "artillery");
            Research("armor", "бронетехника", "army_tanks", "armor");
            Building("civilian", "Фабрика +1 или политвласть +50", "construct_civ_factory", "industrial_complex", "add_political_power = 50");
            Building("military", "Военный завод +1 или политвласть +50", "construct_mil_factory", "arms_factory", "add_political_power = 50");
            Research("industry", "промышленность", "production", "industry");
            Research("electronics", "электроника", "scientific_exchange", "electronics");
            Register("aviation", "Опыт авиации +25", "air_doctrine", "AIR_XP", "air_experience = 25");
            Register("pilots", "Опыт авиации +15, поддержка войны +2%", "build_airforce", "AIR_XP", "air_experience = 15\nadd_war_support = 0.02");
            Research("aircraft", "авиатехника", "air_fighter", "air_equipment");
            Building("airbase", "Авиабаза +2 ур. или опыт авиации +15", "air_bomber", "air_base", "air_experience = 15");
            Register("navy", "Опыт флота +25", "navy_doctrines_tactics", "NAVY_XP", "navy_experience = 25");
            Register("crews", "Опыт флота +15, поддержка войны +2%", "build_navy", "NAVY_XP", "navy_experience = 15\nadd_war_support = 0.02");
            Research("ships", "корабли", "navy_battleship", "naval_equipment");
            Building("dockyard", "Верфь +1 или опыт флота +15", "construct_naval_dockyard", "dockyard", "navy_experience = 15");
        }

        private static void Register(string key, string label, string icon, string filter, string script)
        {
            Rewards.Add(key, label);
            Icons.Add(key, "GFX_goal_generic_" + icon);
            Filters.Add(key, "FOCUS_FILTER_" + filter);
            Scripts.Add(key, script);
        }

        private static void Research(string key, string field, string icon, string category)
        {
            Register(key, "Исследование +50% ×1, " + field, icon, "RESEARCH",
                "add_tech_bonus = { name = @ID@ bonus = 0.5 uses = 1 category = " + category + " }");
        }

        private static void Building(string key, string label, string icon, string type, string fallback)
        {
            bool air = type == "air_base";
            string limit = "is_core_of = ROOT is_controlled_by = ROOT " +
                (type == "dockyard" ? "is_coastal = yes " : "") + "free_building_slots = { building = " +
                type + (air ? " size > 1 }" : " size > 0 include_locked = yes }");
            Register(key, label, icon, "INDUSTRY",
                "if = {\n    limit = { any_owned_state = { " + limit + " } }\n" +
                "    random_owned_controlled_state = {\n        limit = { " + limit + " }\n" +
                (air ? "" : "        add_extra_state_shared_building_slots = 1\n") +
                "        add_building_construction = { type = " + type +
                " level = " + (air ? "2" : "1") + " instant_build = yes }\n    }\n}\n" +
                "else = { " + fallback + " }");
        }

        private static void CheckTag(string tag)
        {
            if (tag == null || !Regex.IsMatch(tag, @"\A[A-Z][A-Z0-9]{2}\z"))
                throw new InvalidDataException(Lang.T("Некорректный тег страны.","Invalid country tag."));
        }

        public static string Descriptor(string tag)
        {
            CheckTag(tag);
            return "version=\"1.0.0\"\ntags={\n    \"National Focuses\"\n    \"Alternative History\"\n}\n" +
                "name=\"Focus Forge - " + tag + "\"\nsupported_version=\"1.20.*\"\n";
        }

        private static string LocText(string text)
        {
            if (text == null || text.Length > 2048)
                throw new InvalidDataException(Lang.T("Недопустимая длина строки локализации.","Invalid localisation string length."));
            string clean = Regex.Replace(Lang.Clean(text).Replace('"', '\''), @"[\p{C}\s\\\[\]\{\}\$§£@#|]+", " ").Trim();
            if (clean.Length == 0) throw new InvalidDataException("Пустая строка локализации.");
            return clean;
        }

        private static void Localize(StringBuilder loc, string key, string value)
        {
            loc.Append(" ").Append(key).Append(":0 \"").Append(LocText(value)).AppendLine("\"");
        }

        private static void Effect(StringBuilder tree, string script)
        {
            foreach (string line in script.Split('\n')) tree.Append("            ").AppendLine(line);
        }

        private static void Transition(Plan plan, string prefix, StringBuilder tree, StringBuilder loc,string color="",bool flag=false)
        {
            bool council = plan.Regime == "anarchism";
            string party = council ? "neutrality" : plan.Regime;
            if (party != "keep")
            {
                if (Array.IndexOf(Parties, party) < 0)
                    throw new InvalidDataException(Lang.T("Неизвестная политическая группа.","Unknown political group."));
                Effect(tree, "add_popularity = { ideology = " + party + " popularity = 0.25 }");
                if (council&&plan.Chief==null)
                {
                    Localize(loc, prefix + "_council", plan.English?"Council of Delegates":"Совет делегатов");
                    Localize(loc, prefix + "_council_desc", plan.English?"Elected representatives of the free communes sit on this council.":"Совет объединяет выборных представителей вольных коммун.");
                    Effect(tree, "create_country_leader = {\n    name = " + prefix + "_council\n    desc = \"" +
                        prefix + "_council_desc\"\n    picture = GFX_portrait_unknown\n" +
                        "    expire = \"1965.1.1\"\n    ideology = anarchism\n    traits = { }\n}");
                }
            }
            if(plan.Chief!=null){
                Localize(loc,prefix+"_leader",plan.Chief.Name);
                Localize(loc,prefix+"_leader_desc",plan.Chief.Bio);
                Effect(tree,"if = { limit = { NOT = { has_character = "+prefix+"_leader } } recruit_character = "+prefix+"_leader }");
                foreach(string side in Parties){
                    if(party!="keep"&&party!=side)continue;
                    string ideology=council?"anarchism":side=="democratic"?"liberalism":side=="communism"?"marxism":side=="fascism"?"fascism_ideology":"despotism";
                    string effect="add_country_leader_role = { character = "+prefix+"_leader promote_leader = yes country_leader = { "+
                        "ideology = "+ideology+" expire = \"1965.1.1.1\" traits = { } } }";
                    if(party=="keep")effect="if = { limit = { has_government = "+side+" } "+effect+" }";
                    Effect(tree,effect);
                }
            }
            if(party!="keep")Effect(tree, "set_politics = { ruling_party = " + party +
                " elections_allowed = " + (party == "democratic" ? "yes" : "no") + " }");
            if(plan.Chief!=null)Effect(tree,"promote_character = "+prefix+"_leader");
            if(plan.Chief!=null)Effect(tree,"set_country_leader_description = { desc = \""+prefix+"_leader_desc\" }");
            if (!String.IsNullOrWhiteSpace(plan.Party))
            {
                Localize(loc, prefix + "_party", plan.Party);
                foreach (string ideology in Parties)
                {
                    if (party != "keep" && party != ideology) continue;
                    string rename = "set_party_name = { ideology = " + ideology + " name = " +
                        prefix + "_party long_name = " + prefix + "_party }";
                    if (party == "keep")
                        rename = "if = { limit = { has_government = " + ideology + " } " + rename + " }";
                    Effect(tree, rename);
                }
            }
            if (!String.IsNullOrWhiteSpace(plan.NewName)||!string.IsNullOrEmpty(color)||flag)
            {
                string cosmetic = prefix + "_state";
                if(!String.IsNullOrWhiteSpace(plan.NewName))foreach (string suffix in new[] { "", "_communism", "_fascism", "_democratic", "_neutrality" })
                {
                    Localize(loc, cosmetic + suffix, plan.NewName);
                    Localize(loc, cosmetic + suffix + "_DEF", plan.NewName);
                }
                Effect(tree, "set_cosmetic_tag = " + cosmetic);
            }
        }

        // Soviet startup scripts can enable paranoia around day 90 even in a custom tree.
        // Re-check after the transition in case the political branch was only 70 days long.
        private static void SovietEffects(int group, int row, int length, StringBuilder tree, StringBuilder loc, string completed=null,bool en=false,bool emitText=true)
        {
            if ((group == 0 && row == length - 1) || (group > 0 && row == 0))
            {
                Effect(tree, "if = {\n    limit = { "+(completed==null?"":completed+" ")+"has_country_flag = SOV_paranoia_system_active_flag }\n" +
                    "    hidden_effect = { SOV_remove_paranoia_effect = yes }\n    custom_effect_tooltip = FF_SOV_paranoia_tt\n}");
            }
            if (row != length - 1) return;
            if (group == 0)
            {
                if(emitText)Localize(loc, "FF_SOV_paranoia_tt", en?"Political paranoia will no longer trigger purges.":"Политическая паранойя больше не приведёт к новым чисткам.");
                Effect(tree, "if = { limit = { has_idea = trotskyite_plot_nsb } remove_ideas = trotskyite_plot_nsb }");
            }
            // Reset detrimental components only. Keep any positive or externally improved values.
            if (group == 2)
            {
                Effect(tree, "if = { limit = { has_idea = SOV_politicized_military } remove_ideas = SOV_politicized_military }");
                Relief(tree, loc, "army", en?"Remove the initial penalties to Red Army organization, doctrine mastery and experience retention.":"Снимаются начальные штрафы Красной армии к организации, освоению доктрин и сохранению опыта.",
                    "SOV_the_red_army_", "-army_org_factor", "-mastery_loss_factor", "+mastery_loss_factor_inverted", "+experience_loss_factor");
            }
            if (group == 3)
                Relief(tree, loc, "industry", en?"Remove the initial Five-Year Plan penalties to production efficiency growth and consumer goods factories.":"Снимаются штрафы пятилетки к росту эффективности производства и доле фабрик на товары народного потребления.",
                    "SOV_fyp_", "-production_factory_efficiency_gain_factor", "+consumer_goods_factor");
            if (group == 4)
                Relief(tree, loc, "air", en?"Remove initial Soviet aviation penalties to safety, training, night operations and bad weather operations.":"Снимаются начальные штрафы советской авиации к безопасности полётов, боевой подготовке и действиям ночью и в непогоду.",
                    "SOV_soviet_airforce_", "+air_accidents_factor", "-air_ace_generation_chance_factor", "+air_night_penalty",
                    "+air_weather_penalty", "+air_wing_xp_loss_when_killed_factor", "-air_training_xp_gain_factor");
        }

        private static void Relief(StringBuilder tree, StringBuilder loc, string branch, string tip, string prefix, params string[] variables)
        {
            string key = "FF_SOV_" + branch + "_tt";
            Localize(loc, key, tip);
            Effect(tree, "custom_effect_tooltip = " + key + "\nhidden_effect = {");
            foreach (string item in variables)
            {
                string name = prefix + item.Substring(1);
                string comparison = item[0] == '+' ? " > 0" : " < 0";
                Effect(tree, "    if = { limit = { check_variable = { " + name + comparison +
                    " } } set_variable = { " + name + " = 0 } }");
            }
            Effect(tree, "    force_update_dynamic_modifier = yes\n}");
        }

        internal static string Id(string prefix, int index)
        {
            return prefix + "_" + (index + 1).ToString("D2", CultureInfo.InvariantCulture);
        }

        static void Multi(StringBuilder tree,string kind,List<int> indices,string prefix){
            if(indices.Count==0)return;
            tree.Append("        ").Append(kind).Append(" = {");
            foreach(int i in indices)tree.Append(" focus = ").Append(Id(prefix,i));
            tree.AppendLine(" }");
        }
        static Plan Route(Plan plan,int j){
            if(j==0)return plan;
            var o=plan.Alternatives[j-1];
            return new Plan{Language=plan.Language,Regime=o.Regime,NewName=o.NewName,Party=o.Party,Chief=plan.LeaderAt(j)};
        }
        static void PoliticalRoutes(Plan plan,List<Spot> graph,string prefix,StringBuilder tree,StringBuilder loc){
            var choices=Layout.Choices(graph);
            if(choices.Count!=plan.Paths)throw new InvalidDataException(Lang.T("Проверьте число политических развилок.","Check the number of political choices."));
            for(int j=0;j<choices.Count;j++){
                if(plan.LeaderAt(j)!=null)continue; // already installed by the candidate focus
                Plan p=Route(plan,j);
                var actions=new StringBuilder();
                Transition(p,prefix+"_path"+(j+1),actions,loc,plan.MapColor(j),PathFlags.Has(plan,j));
                if(actions.Length==0)continue;
                Effect(tree,"if = {\n    limit = { has_completed_focus = "+Id(prefix,choices[j])+" }");
                tree.Append(actions);
                Effect(tree,"}");
            }
        }
        public static void Write(string folder, Plan plan)
        {
            if(plan==null)throw new InvalidDataException(Lang.T("Нет дерева для установки.","There is no tree to install."));
            plan.Check();Wars.Ready(plan);
            CheckTag(plan.Tag);
            var graph=plan.LayoutInfo();
            var routes=new Dictionary<int,int>();
            if(plan.Paths>0){
                var choices=Layout.Choices(graph);
                for(int j=0;j<choices.Count;j++)if(plan.Shape==1||plan.LeaderAt(j)!=null)routes.Add(choices[j],j);
            }
            int length = Math.Max(1,plan.Nodes.Count / 6);
            int[] counts=new int[6],rows=new int[6];
            if(graph!=null)foreach(var s in graph)counts[s.Group]++;
            int singleChange=plan.Paths==0?Transitions.Index(plan):-1;
            string sovietGate=plan.Tag=="SOV"&&plan.Paths>0?(plan.Shape==1?Transitions.Gate(plan):"has_completed_focus = FF_"+plan.Tag+"_"+counts[0].ToString("D2",CultureInfo.InvariantCulture)):null;
            string prefix = "FF_" + plan.Tag;
            string filename = "ff_" + plan.Tag;
            var tree = new StringBuilder();
            var loc = new StringBuilder();
            Localize(loc, prefix + "_tree", plan.Title);
            tree.AppendLine("focus_tree = {");
            tree.AppendLine("    id = " + prefix + "_tree");
            tree.AppendLine("    country = { factor = 0 modifier = { add = 1000 tag = " + plan.Tag + " } }");
            tree.AppendLine("    default = no");
            tree.AppendLine("    reset_on_civilwar = no");
            tree.AppendLine("    initial_show_position = { focus = " + Id(prefix, plan.Paths>0?Math.Max(0,graph.FindIndex(z=>z.Group==2)):0) + " }");
            long below=graph==null?length*300+200L:(graph.Max(q=>q.Y)+2)*160L;
            tree.AppendLine("    continuous_focus_position = { x = 50 y = " + below + " }");
            for (int i = 0; i < plan.Nodes.Count; i++)
            {
                Focus node = plan.Nodes[i];
                bool extended=graph!=null && Extras.Rewards.ContainsKey(node.Reward);
                if (node == null || node.Reward == null || (!extended&&!Scripts.ContainsKey(node.Reward)) ||
                    (node.Days != 35 && node.Days != 49 && node.Days != 70))
                    throw new InvalidDataException(Lang.T("Неверная награда или длительность фокуса №","Invalid reward or duration for focus #") + (i + 1) + ".");
                string id = Id(prefix, i);
                int group = i / length, row = i % length;
                int x = group == 0 ? 6 : 3 * (group - 1);
                int y = group == 0 ? row : length + row;
                int parent = row == 0 && group > 0 ? length - 1 : i - 1;
                int total=length;
                if(graph!=null){
                    Spot a=graph[i];x=a.X;y=a.Y;group=a.Group;
                    row=rows[group]++;
                    total=counts[group];
                }
                Localize(loc, id, node.Name);
                Localize(loc, id + "_desc", node.Desc);
                tree.AppendLine();
                tree.AppendLine("    focus = {");
                tree.AppendLine("        id = " + id);
                tree.AppendLine("        icon = GFX_" + IconPicker.Pick(node));
                if(graph!=null){
                    foreach(int required in graph[i].All)tree.AppendLine("        prerequisite = { focus = "+Id(prefix,required)+" }");
                    Multi(tree,"prerequisite",graph[i].Any,prefix);
                    Multi(tree,"mutually_exclusive",graph[i].Excludes,prefix);
                }else if (parent >= 0) tree.AppendLine("        prerequisite = { focus = " + Id(prefix, parent) + " }");
                tree.AppendLine("        x = " + x);
                tree.AppendLine("        y = " + y);
                tree.AppendLine("        cost = " + (node.Days / 7));
                tree.AppendLine("        ai_will_do = { factor = 1 }");
                string filters = (extended?Extras.Filters:Filters)[node.Reward];
                if (group <= 1 && filters != "FOCUS_FILTER_POLITICAL") filters += " FOCUS_FILTER_POLITICAL";
                tree.AppendLine("        search_filters = { " + filters + " }");
                string gate=Influence.Availability(plan,node,group,graph==null?length-1:counts[0]-1);
                string conditions=WarEffects.Conditions(plan,node);
                if(!String.IsNullOrWhiteSpace(conditions))gate=String.IsNullOrEmpty(gate)?"available = { "+conditions+" }":gate.Substring(0,gate.LastIndexOf('}'))+conditions+" }";
                if(!string.IsNullOrEmpty(gate))tree.AppendLine("        "+gate);
                tree.AppendLine("        completion_reward = {");
                Effect(tree, (extended?Extras.Scripts:Scripts)[node.Reward].Replace("@ID@", id));
                if (plan.Tag == "SOV") {
                    int oldGroup = plan.Paths==0 ? group : group==2?3:group==3?2:group;
                    string completed=group>0&&row==0?sovietGate:null;
                    if(plan.Shape==1&&group==0){
                        if(i==singleChange||routes.ContainsKey(i))SovietEffects(0,0,1,tree,loc,null,plan.English,i==singleChange||routes[i]==0);
                    }else SovietEffects(oldGroup,row,total,tree,loc,completed,plan.English);
                }
                int path;
                if(routes.TryGetValue(i,out path))Transition(Route(plan,path),prefix+"_path"+(path+1),tree,loc,plan.MapColor(path),PathFlags.Has(plan,path));
                if(i==singleChange)Transition(plan,prefix,tree,loc,plan.MapColor(0),PathFlags.Has(plan,0));
                if(plan.Shape==0&&plan.Paths>0&&group==0&&row==total-1)PoliticalRoutes(plan,graph,prefix,tree,loc);
                string story=StoryEvents.Trigger(plan,i);
                if(!string.IsNullOrEmpty(story))Effect(tree,story);
                string tip=Decisions.Tooltip(plan,i);
                if(tip.Length>0)Effect(tree,tip);
                string influence=Influence.Script(plan,node);
                if(!string.IsNullOrEmpty(influence))Effect(tree,influence);
                string conflict=WarEffects.Script(plan,node);
                if(!string.IsNullOrEmpty(conflict))Effect(tree,conflict);
                tree.AppendLine("        }");
                tree.AppendLine("    }");
            }
            tree.AppendLine("}");

            Directory.CreateDirectory(folder);
            if (Directory.GetFileSystemEntries(folder).Length != 0 ||
                (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(Lang.T("Для сборки мода нужна пустая локальная папка.","Choose an empty local folder to build the mod."));
            string focuses = Path.Combine(folder, "common", "national_focus");
            Directory.CreateDirectory(focuses);
            File.WriteAllText(Path.Combine(folder, "descriptor.mod"), Descriptor(plan.Tag), Plain);
            File.WriteAllText(Path.Combine(focuses, filename + ".txt"), tree.ToString(), Plain);
            Succession.Write(plan,prefix,folder);
            MapColors.Write(plan,folder);
            Bookmarks.Write(plan,folder,graph);
            PathFlags.Write(plan,folder);
            StoryEvents.Write(plan,folder);
            foreach(var pair in Decisions.Export(plan)){
                if(!Decisions.SafePath(pair.Key))throw new IOException(Lang.T("Недопустимый путь решения.","Invalid decision path."));
                string file=Path.Combine(folder,pair.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    output.Write(pair.Value,0,pair.Value.Length);
            }
            loc.Append(Decisions.Localization(plan));
            loc.Append(StoryEvents.Localization(plan));
            foreach (string language in plan.Language==null?new[] { "russian", "english" }:new[]{plan.Language})
            {
                string directory = Path.Combine(folder, "localisation", language);
                Directory.CreateDirectory(directory);
                string file = Path.Combine(directory, filename + "_l_" + language + ".yml");
                File.WriteAllText(file, "l_" + language + ":\r\n" + loc.ToString(), Bom);
            }
        }
    }
}
