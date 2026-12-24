using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Forge
{
    internal static class WarEffectTests
    {
        private static int checks;
        private static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception("War effect check failed: " + detail);
            checks++;
        }
        private static void Reject(Action run, string detail)
        {
            try { run(); }
            catch (InvalidDataException) { checks++; return; }
            throw new Exception("Invalid war accepted: " + detail);
        }
        private static bool Balanced(string script)
        {
            int depth = 0;
            foreach (char c in script)
            {
                if (c == '{') depth++;
                if (c == '}' && --depth < 0) return false;
            }
            return depth == 0;
        }

        public static void Run()
        {
            checks = 0;
            var p = new Plan { Tag = "GER" };
            var f = new Focus { WarTargets = null };
            Check(WarEffects.Conditions(p, f) == "" && WarEffects.Script(p, f) == "" && f.WarTargets.Count == 0, "legacy defaults");
            f.WarTargets.AddRange(new[] { "FRA", "ENG" });
            string rules = WarEffects.Conditions(p, f);
            string script = WarEffects.Script(p, f);
            Check(Balanced(rules) && Balanced(script), "war script braces");
            Check(!rules.Contains("available =") && !rules.Contains("bypass =") && rules.StartsWith("OR = {"), "shared availability");
            Check(rules.Contains("OR = { NOT = { country_exists = FRA } has_war_with = FRA"), "preserve nonwar rewards for resolved targets");
            Check(Regex.Matches(script, "declare_war_on =").Count == 2 && !script.Contains("create_wargoal"), "two direct declarations");
            foreach (string t in f.WarTargets)
            {
                foreach (string key in new[] { "country_exists", "has_war_with", "is_in_faction_with", "has_non_aggression_pact_with", "has_truce_with", "is_subject_of" })
                    Check(rules.Contains(key + " = " + t) && script.Contains(key + " = " + t), "recheck " + key + " for " + t);
                Check(script.Contains("declare_war_on = { target = " + t + " type = annex_everything }"), "war goal " + t);
                Check(script.Contains("NOT = { " + t + " = { is_subject_of = ROOT } }"), "do not attack own subjects");
            }
            f.CivilWar = "auto";
            string both = WarEffects.Script(p, f);
            Check(both.Contains("declare_war_on") && both.Contains("start_civil_war") && Balanced(both), "combined effects");
            f.WarTargets.Clear();
            rules = WarEffects.Conditions(p, f);
            script = WarEffects.Script(p, f);
            Check(rules == "has_civil_war = no num_of_controlled_states > 1" && script.Contains(rules), "civil war guards");
            Check(Regex.Matches(script, "start_civil_war").Count == 4 &&
                Regex.Matches(script, "else_if").Count == 3 && !script.Contains("ruling_party"), "single mutually exclusive branch at runtime");
            foreach (string side in new[] { "communism", "fascism", "neutrality", "democratic" })
            {
                Check(script.Contains("has_government = " + side) &&
                    !script.Contains("has_government = " + side + " } start_civil_war = { ideology = " + side), "opposition for " + side);
                f.CivilWar = side;
                string explicitSide = WarEffects.Script(p, f);
                Check(explicitSide.Contains("else = { start_civil_war = { ideology = " + side + " size = 0.4 }") &&
                    explicitSide.Contains("has_government = " + side) && Balanced(explicitSide), "explicit rebels " + side);
            }
            foreach (string bad in new [] { "communism }", "anarchism", "democratic\n", "AUTO", "fake" })
            {
                f.CivilWar = bad;
                Reject(() => WarEffects.Script(p, f), "ideology token");
            }
            f.CivilWar = "";
            foreach (string bad in new [] { null, "GER", "ger", "USA ", "ENG\n", "DYN", "FRA }", "FROM", "0AB" })
            {
                f.WarTargets = new List<string> { bad };
                Reject(() => WarEffects.Conditions(p, f), "country token");
            }
            f.WarTargets = new List<string> { "USA", "USA" };
            Reject(() => WarEffects.Validate(p, f), "duplicate target");
            Console.WriteLine("War effect checks: " + checks);
        }
    }
}
