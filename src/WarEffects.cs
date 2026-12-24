using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Forge
{
    internal static class WarEffects
    {
        private static readonly Dictionary<string, string> Opposite =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                {"communism", "fascism"}, {"fascism", "communism"},
                {"democratic", "neutrality"}, {"neutrality", "democratic"}
            };

        public static void Validate(Plan p, Focus f)
        {
            if (f.WarTargets == null) f.WarTargets = new List<string>();
            if (!String.IsNullOrEmpty(f.CivilWar) && f.CivilWar != "auto" && !Opposite.ContainsKey(f.CivilWar))
                throw new InvalidDataException(Lang.T("Проверьте идеологию повстанцев для гражданской войны.","Check the rebel ideology for the civil war."));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string tag in f.WarTargets)
            {
                if (tag == null || !Regex.IsMatch(tag, @"\A[A-Z]{3}\z") || !Countries.All.ContainsKey(tag) || tag == p.Tag)
                    throw new InvalidDataException(Lang.T("Для объявления войны выберите другую страну из списка.","Select another country from the list as the war target."));
                if (!seen.Add(tag))
                    throw new InvalidDataException(Lang.T("Цель войны '","War target ") + tag + Lang.T("' указана дважды в одном фокусе."," appears twice in one focus."));
            }
        }

        // Match the vanilla country-scope state check before splitting the country.
        private const string CanRevolt = "has_civil_war = no num_of_controlled_states > 1";

        private static string CanAttack(string tag)
        {
            return "country_exists = " + tag +
                " NOT = { tag = " + tag + " }" +
                " NOT = { has_war_with = " + tag + " }" +
                " NOT = { is_in_faction_with = " + tag + " }" +
                " NOT = { has_non_aggression_pact_with = " + tag + " }" +
                " NOT = { has_truce_with = " + tag + " }" +
                " NOT = { is_subject_of = " + tag + " }" +
                " NOT = { " + tag + " = { is_subject_of = ROOT } }";
        }

        private static string Resolved(string tag)
        {
            return "OR = { NOT = { country_exists = " + tag + " } has_war_with = " + tag + " tag = " + tag + " }";
        }

        // Contents of a single available block. Never auto-complete a route choice:
        // bypassing a shared focus would discard other rewards and leadership changes.
        public static string Conditions(Plan p, Focus f)
        {
            Validate(p, f);
            var rules = new List<string>();
            if (!String.IsNullOrEmpty(f.CivilWar)) rules.Add(CanRevolt);
            if (f.WarTargets.Count > 0)
            {
                string open = String.Join(" ", f.WarTargets.Select(t => "AND = { " + CanAttack(t) + " }"));
                string resolved = String.Join(" ", f.WarTargets.Select(Resolved));
                rules.Add("OR = { " + open + " AND = { " + resolved + " } }");
            }
            return String.Join(" ", rules);
        }

        private static string Revolt(string side)
        {
            // Omitting ruling_party preserves the player's government, including a
            // leader and ideology set by another reward in the same focus.
            return "start_civil_war = { ideology = " + side + " size = 0.4 }";
        }

        private static string Insurgency(string side)
        {
            string body;
            if (side == "auto")
            {
                // Check the government at completion, not the starting party in 1936.
                body = String.Join("\n    ", Opposite.Select((pair, i) =>
                    (i == 0 ? "if" : "else_if") + " = { limit = { has_government = " + pair.Key +
                    " } " + Revolt(pair.Value) + " }"));
            }
            else
            {
                body = "if = { limit = { has_government = " + side + " } " + Revolt(Opposite[side]) +
                    " }\n    else = { " + Revolt(side) + " }";
            }
            return "if = {\n    limit = { " + CanRevolt + " }\n    " + body + "\n}";
        }

        public static string Script(Plan p, Focus f)
        {
            Validate(p, f);
            var commands = new List<string>();
            // A declaration can immediately pull another target into the same war.
            // Re-evaluate the entire guard individually before each declaration.
            foreach (string tag in f.WarTargets)
                commands.Add("if = {\n    limit = { " + CanAttack(tag) + " }\n" +
                    "    declare_war_on = { target = " + tag + " type = annex_everything }\n}");
            if (!String.IsNullOrEmpty(f.CivilWar)) commands.Add(Insurgency(f.CivilWar));
            return String.Join("\n", commands);
        }
    }
}
