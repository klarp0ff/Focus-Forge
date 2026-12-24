using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Forge
{
    // Extra choices for the multi-path editor only. All effects are fixed game
    // script. @ID@ is the generated focus localisation key, never free text.
    internal static class Extras
    {
        public static readonly Dictionary<string,string> Rewards = new Dictionary<string,string>(StringComparer.Ordinal);
        public static readonly Dictionary<string,string> Icons = new Dictionary<string,string>(StringComparer.Ordinal);
        public static readonly Dictionary<string,string> Filters = new Dictionary<string,string>(StringComparer.Ordinal);
        public static readonly Dictionary<string,string> Scripts = new Dictionary<string,string>(StringComparer.Ordinal);

        static Extras()
        {
            // The one-key effect remains supported in 1.20 and picks the default
            // template when deeper faction mechanics are active. Never leave a
            // faction or enlist another country as a side effect of this focus.
            Add("alliance", "Основать альянс с названием фокуса или политвласть +50",
                "alliance", "POLITICAL",
                "if = {\n" +
                "    limit = { is_in_faction = no is_subject = no has_civil_war = no has_capitulated = no }\n" +
                "    create_faction = @ID@\n" +
                "}\nelse = { add_political_power = 50 }");

            const string peaceful = "has_war = no has_capitulated = no NOT = { has_opinion_modifier = offered_support }";
            Add("diplomacy", "Отношение случайного мирного соседа +25 на 24 мес. или политвласть +35",
                "improve_relations", "POLITICAL",
                Choose("any_neighbor_country", "random_neighbor_country", peaceful,
                       "add_opinion_modifier = { target = ROOT modifier = offered_support }", "35"));

            const string core = "is_core_of = ROOT is_controlled_by = ROOT impassable = no";
            Add("infrastructure", "Инфраструктура +1 ур. или политвласть +50",
                "construct_infrastructure", "INDUSTRY",
                Choose("any_owned_state", "random_owned_controlled_state",
                       core + " free_building_slots = { building = infrastructure size > 0 include_constructions = yes }",
                       "add_building_construction = { type = infrastructure level = 1 instant_build = yes }", "50"));
            Add("steel", "Сталь +6 в национальном регионе или политвласть +35",
                "production2", "INDUSTRY",
                Choose("any_owned_state", "random_owned_controlled_state", core,
                       "add_resource = { type = steel amount = 6 }", "35"));

            Research("mechanization", "механизация", "army_motorized", "cat_mechanized_equipment");
            Research("light_air", "лёгкая авиация", "air_fighter2", "light_air");
            Research("submarines", "подводные лодки", "navy_submarine", "ss_tech");
            Research("logistics", "логистика", "construction2", "logistics_tech");
            Check();
        }

        private static void Add(string key, string label, string sprite, string filter, string script)
        {
            Rewards.Add(key, label);
            Icons.Add(key, "GFX_goal_generic_" + sprite);
            Filters.Add(key, "FOCUS_FILTER_" + filter);
            Scripts.Add(key, script);
        }

        private static string Choose(string anyScope, string randomScope, string eligibility, string effect, string fallback)
        {
            // Reuse the exact same eligibility test so a failed roll cannot waste a focus.
            return "if = {\n" +
                   "    limit = { " + anyScope + " = { " + eligibility + " } }\n" +
                   "    " + randomScope + " = {\n" +
                   "        limit = { " + eligibility + " }\n" +
                   "        " + effect + "\n" +
                   "    }\n}\nelse = { add_political_power = " + fallback + " }";
        }

        private static void Research(string key, string label, string sprite, string category)
        {
            Add(key, "Исследование +50% ×1, " + label, sprite, "RESEARCH",
                "add_tech_bonus = { name = @ID@ bonus = 0.5 uses = 1 category = " + category + " }");
        }

        public static void Check()
        {
            if (Rewards.Count != 8 || Icons.Count != Rewards.Count || Filters.Count != Rewards.Count ||
                Scripts.Count != Rewards.Count)
                throw new InvalidDataException(Lang.T("Неполный набор дополнительных наград.","Incomplete set of additional rewards."));
            foreach (var item in Rewards)
            {
                string key = item.Key, icon, filter, script;
                if (!Regex.IsMatch(key, @"\A[a-z_]+\z") || String.IsNullOrWhiteSpace(item.Value) ||
                    !Icons.TryGetValue(key, out icon) || !Regex.IsMatch(icon ?? "", @"\AGFX_goal_generic_[a-z0-9_]+\z") ||
                    !Filters.TryGetValue(key, out filter) || !Regex.IsMatch(filter ?? "", @"\AFOCUS_FILTER_(POLITICAL|INDUSTRY|RESEARCH)\z") ||
                    !Scripts.TryGetValue(key, out script) || String.IsNullOrWhiteSpace(script) ||
                    Regex.Matches(script, "@ID@").Count != (key == "alliance" || filter == "FOCUS_FILTER_RESEARCH" ? 1 : 0) ||
                    !Regex.IsMatch(script.Replace("@ID@", "FF_TEST"), @"\A[A-Za-z0-9_ .=>{}\n]+\z"))
                    throw new InvalidDataException(Lang.T("Ошибка в дополнительной награде ","Error in extra reward ") + key + ".");
                int depth = 0;
                foreach (char c in script)
                {
                    if (c == '{') depth++;
                    if (c == '}') depth--;
                    if (depth < 0) break;
                }
                if (depth != 0) throw new InvalidDataException(Lang.T("Незакрытые скобки в награде ","Unbalanced braces in reward ") + key + ".");
            }
        }
    }
}
