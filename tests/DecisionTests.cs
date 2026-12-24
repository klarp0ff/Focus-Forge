using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Forge
{
    internal static class DecisionTests
    {
        private static int checks;
        private static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception("Decision test failed: " + detail);
            checks++;
        }
        private static void Reject(Action action, string detail)
        {
            try { action(); }
            catch (InvalidDataException) { checks++; return; }
            throw new Exception("Decision accepted: " + detail);
        }

        public static void Run()
        {
            checks = 0;
            var p = new Plan { Tag = "GER", Mechanics = null };
            for (int i = 0; i < 12; i++) p.Nodes.Add(new Focus());
            Decisions.Validate(p);
            Check(Decisions.Export(p).Count == 0 && Decisions.Localization(p) == "", "legacy project");
            var m = p.Mechanics;
            m.Title = "Местные инициативы";
            var a = new Choice { Title = "Создать совет", Desc = "Собираем представителей.", Effect = "unity", Power = 35, Unlock = 2 };
            var b = new Choice { Title = "Обучить резерв", Desc = "Развиваем учебные центры.", Effect = "training", Cooldown = 120, Requires = 1, Power = 70 };
            m.Items.Add(a);
            m.Items.Add(b);
            var files = Decisions.Export(p);
            Check(files.Count == 2 && files.Keys.All(Decisions.SafePath), "standalone paths");
            string category = Encoding.UTF8.GetString(files[Decisions.CategoryFile]);
            string choices = Encoding.UTF8.GetString(files[Decisions.ChoiceFile]);
            string loc = Decisions.Localization(p);
            Check(category.Contains("allowed = { tag = GER }") && choices.Contains("allowed = { tag = GER }"), "country restriction");
            Check(choices.Contains("has_completed_focus = FF_GER_02") &&
                Decisions.Tooltip(p, 1) == "unlock_decision_tooltip = FF_GER_choice_01" &&
                Decisions.Tooltip(p, 0) == "", "focus unlock");
            Check(choices.Contains("set_country_flag = FF_GER_choice_01_done") &&
                choices.Contains("has_country_flag = FF_GER_choice_01_done"), "linked choices");
            Check(choices.Contains("fire_only_once = yes") && choices.Contains("fire_only_once = no") &&
                choices.Contains("days_re_enable = 120") && choices.Contains("cost = 70"), "cost and repeat");
            Check(choices.Contains("army_experience = 5") && choices.Contains("add_stability = 0.02") &&
                !choices.Contains(a.Title) && loc.Contains(a.Title) && loc.Contains(b.Desc) &&
                loc.Contains("FF_GER_choice_02_need:"), "effects and labels");
            foreach (string effect in Decisions.Effects)
            {
                b.Effect = effect;
                Check(!Decisions.Describe(effect).StartsWith("Неизвестный") && Decisions.Export(p).Count == 2, effect);
            }
            b.Effect = "script = { }";
            Reject(() => Decisions.Export(p), "injected effect");
            b.Effect = "army";
            b.Requires = 2;
            Reject(() => Decisions.Validate(p), "cyclic dependency");
            b.Requires = 1;
            a.Requires = 2;
            Reject(() => Decisions.Validate(p), "forward dependency");
            a.Requires = 0;
            b.Power = -1;
            Reject(() => Decisions.Validate(p), "negative cost");
            b.Power = 75;
            b.Cooldown = 3651;
            Reject(() => Decisions.Validate(p), "cooldown");
            b.Cooldown = 0;
            b.Unlock = p.Nodes.Count + 1;
            Reject(() => Decisions.Validate(p), "unknown focus");
            p.Flexible = true;
            p.Paths = 2;
            var choicesByRoute = Layout.Choices(p.LayoutInfo());
            a.Unlock = choicesByRoute[0] + 1;
            b.Unlock = choicesByRoute[1] + 1;
            Reject(() => Decisions.Validate(p), "mutually exclusive route chain");
            b.Requires = 0;
            Decisions.Validate(p);
            b.Requires = 1;
            p.Paths = 0;
            b.Unlock = 0;
            b.Title = a.Title;
            Reject(() => Decisions.Validate(p), "duplicate title");
            b.Title = "Советники";
            b.Desc = "$bad_key$";
            Reject(() => Decisions.Validate(p), "localisation injection");
            b.Desc = "Согласуем план.";
            m.Hidden.Add(@"..\..\bad");
            Reject(() => Decisions.Validate(p), "path in hidden ID");
            m.Hidden.Clear();
            m.Hidden.Add("missing_named_fixture_choice_123");
            Reject(() => Decisions.Export(p), "missing vanilla ID");
            m.Hidden.Clear();

            const string fake = "\uFEFF# hidden = { fake definition\nalpha = {\r\n" +
                "    first = { text = \"} # { \\\"\" allowed = { always = yes } }\r\n" +
                "    second = { # allowed = {\n        visible = { flag = yes }\r\n    }\r\n}\r\n";
            const string guard = " NOT = { tag = GER } ";
            Check(Decisions.PatchText(fake, "GER", "first", false) ==
                fake.Replace("allowed = { always", "allowed = {" + guard + " always"), "preserve existing allowed trigger");
            Check(Decisions.PatchText(fake, "GER", "second", false) ==
                fake.Replace("second = {", "second = { allowed = {" + guard + "} "), "add scoped guard");
            Check(Decisions.PatchText(fake, "GER", "alpha", true) ==
                fake.Replace("alpha = {", "alpha = { allowed = {" + guard + "} "), "guard category");
            Check(Decisions.PatchText(fake, "GER", "first", true) == fake, "only correct level");
            Check(Decisions.PatchText(fake + "{", "GER", "first", false) == fake + "{", "skip unbalanced file");
            Check(Decisions.PatchText(fake, "GER", "hidden", true) == fake, "ignore comments");
            Check(Decisions.SafePath(@"common\decisions\GER.txt") &&
                Decisions.SafePath(@"common\decisions\categories\GER_decision_categories.txt") &&
                Decisions.SafePath(@"common\decisions\_generic_decisions.txt") &&
                Decisions.SafePath(@"common\decisions\MTG_congress.txt"), "valid overlays");
            foreach (var bad in new [] { @"common\decisions\..\ideas\GER.txt", @"common\decisions\CON.txt",
                @"common\decisions\misc.txt", @"common\decisions\categories\GER.txt", @"C:\GER.txt",
                @"common\decisions\GER.txt:stream", @"common\decisions\GER.txt.bak" })
                Check(!Decisions.SafePath(bad), bad);

            // If available, read the local installation without writing tests into its directories.
            if (!String.IsNullOrEmpty(Countries.Game) && File.Exists(Path.Combine(Countries.Game, @"common\decisions\GER.txt")))
            {
                var catalog = Decisions.Catalog("GER");
                if (catalog.ContainsKey("GER_mefo_bills_category") && catalog.ContainsKey("GER_cancel_mefos"))
                {
                    m.Items.Clear();
                    m.Hidden.Add("GER_mefo_bills_category");
                    m.Hidden.Add("GER_cancel_mefos");
                    var replacements = Decisions.Export(p);
                    Check(replacements.Count == 2 && replacements.Keys.All(Decisions.SafePath), "local scoped overlays");
                    foreach (var file in replacements)
                    {
                        string original = Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Countries.Game, file.Key)));
                        string copy = Encoding.UTF8.GetString(file.Value);
                        Check(copy != original && copy.Length > original.Length &&
                            (copy.Replace(" allowed = {" + guard + "} ", "") == original ||
                             copy.Replace(guard, "") == original), "only added scoped exclusion");
                    }
                    Console.WriteLine("Local decision catalog, GER: " + catalog.Count);
                }
            }
            Console.WriteLine("Decision checks: " + checks);
        }
    }
}
