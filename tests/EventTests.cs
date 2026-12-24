using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge
{
    internal static class EventTests
    {
        private static void Check(bool success, string label)
        {
            if (!success) throw new Exception("Story events - " + label);
        }

        private static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            catch (IOException) { return; }
            throw new Exception("Story events accepted invalid input.");
        }

        private static StoryEvent Entry(bool world, int focus, string effect)
        {
            return new StoryEvent {
                World = world, Focus = focus, Effect = effect,
                Title = world ? "The harbour reopens" : "The docks vote",
                Desc = "A \u00abnew agreement\u00bb \u2014 approved at dawn.",
                Option = "The \"agreement\" stands.", PhotoQuery = "port cranes 1936"
            };
        }

        private static Plan Scenario()
        {
            var p = new Plan {
                Tag = "USA", Language = "english", Title = "The port dispute", Regime = "democratic",
                Shape = 1, Flexible = true, Paths = 2, Events = new EventPack()
            };
            p.Alternatives.Add(new Outcome { Regime = "neutrality" });
            p.Nodes.Add(new Focus { Reward = "strike" });
            p.Nodes.Add(new Focus { Reward = "diplomacy" });
            p.Nodes.Add(new Focus { Reward = "industry" });
            p.Nodes.Add(new Focus { Reward = "armor" });
            p.Nodes.Add(new Focus { Reward = "navy" });
            for (int i = 0; i < p.Nodes.Count; i++)
            {
                p.Nodes[i].Name = "Workshop " + (i + 1);
                p.Nodes[i].Desc = "A local meeting.";
                p.Nodes[i].Days = 35;
            }
            p.Events.Items.Add(Entry(false, 1, "power"));
            p.Events.Items.Add(Entry(true, 2, "stability"));
            return p;
        }

        private static MediaArt Fixture(bool world)
        {
            var pixels = new byte[world ? 397 * 153 * 4 : 210 * 176 * 4];
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            return new MediaArt { World = world, Pixels = Convert.ToBase64String(pixels) };
        }

        private static void CheckTexture(string root, int slot, int w, int h)
        {
            byte[] dds = File.ReadAllBytes(Path.Combine(root, StoryEvents.Texture(slot)));
            Check(dds.Length == 128 + w * h * 4 && Encoding.ASCII.GetString(dds, 0, 4) == "DDS " &&
                BitConverter.ToInt32(dds, 12) == h && BitConverter.ToInt32(dds, 16) == w, "event DDS dimensions");
        }

        private static void RoundTrip(string spool, Plan p)
        {
            string root = Path.Combine(spool, "story-mod");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "descriptor.mod"), "name=\"" + Install.Name + "\"\n");
            Install.Commit(root, p);
            var files = new[] { StoryEvents.EventFile, StoryEvents.PictureFile, StoryEvents.Texture(1), StoryEvents.Texture(2) };
            Check(files.All(rel => File.Exists(Path.Combine(root, rel))), "manifest installation");
            var focuses = Regex.Split(File.ReadAllText(Path.Combine(root, Install.Owned[0])), @"(?m)^\s*focus\s*=\s*\{").Skip(1).ToList();
            Check(focuses[0].Contains(StoryEvents.Trigger(p, 0)) && focuses[1].Contains(StoryEvents.Trigger(p, 1)) &&
                focuses.Skip(2).All(f => !f.Contains("ff_story_usa.")), "precise focus linkage");
            Check(File.ReadAllText(Path.Combine(root, Install.Owned[2])).Contains(StoryEvents.Localization(p)), "localization attached to mod");
            string script = Path.Combine(root, StoryEvents.EventFile);
            var original = File.ReadAllBytes(script);
            File.AppendAllText(script, "# manual edit\n");
            Reject(() => Install.RestoreAt(root));
            File.WriteAllBytes(script, original);
            p.Events.Disabled = true;
            Install.Commit(root, p);
            Check(files.All(rel => !File.Exists(Path.Combine(root, rel))) &&
                !File.ReadAllText(Path.Combine(root, Install.Owned[0])).Contains("ff_story_usa."), "disable removes installed events");
            p.Events.Disabled = false;
            Install.Commit(root, p);
            var history = Plan.Load(Install.RestoreAt(root));
            Check(history.Events.Items.Count == 2 && history.Events.Items.All(e => e.Photo.HasImage) &&
                files.All(rel => !File.Exists(Path.Combine(root, rel))), "archived event project and cleanup");
        }

        public static void Run(string spool)
        {
            var p = Scenario();
            StoryEvents.Validate(p);
            Check(StoryEvents.Trigger(p, 0).StartsWith("country_event = { id = ff_story_usa.1 "), "domestic focus");
            Check(StoryEvents.Trigger(p, 1).StartsWith("news_event = { id = ff_story_usa.2 "), "world focus");
            Check(StoryEvents.Trigger(p, 2) == "", "no trigger on other focuses");
            string directory = Path.Combine(spool, "story-stock");
            StoryEvents.Write(p, directory);
            var script = File.ReadAllText(Path.Combine(directory, StoryEvents.EventFile));
            Check(script.Contains("add_namespace = ff_story_usa") && Regex.Matches(script, "is_triggered_only = yes").Count == 2, "triggered events");
            var sections = Regex.Split(script, @"(?m)^news_event = \{");
            Check(sections.Length == 2 && sections[0].Contains("add_political_power = 25") && !sections[0].Contains("major = yes"), "domestic reward");
            var options = Regex.Split(sections[1], @"option = \{");
            Check(options.Length == 3 && options[0].Contains("major = yes"), "major news");
            Check(options[1].Contains("trigger = { tag = USA }") && options[1].Contains("add_stability = 0.02") &&
                options[2].Contains("NOT = { tag = USA }") && !options[2].Contains("add_stability"), "no reward for observers");
            Check(!script.Contains("port cranes") && !script.Contains("The docks vote"), "only fixed scripts");
            Check(script.Contains("GFX_report_event_generic_strike") && script.Contains("GFX_news_event_generic_handshake") &&
                !File.Exists(Path.Combine(directory, StoryEvents.PictureFile)), "stock sprite fallback");
            Reject(() => StoryEvents.Write(p, directory));

            var loc = StoryEvents.Localization(p);
            Check(Regex.Matches(loc, @"(?m)^ ff_story_usa\.[12]\.[tdab]:0 ""[^""\r\n]*""\r?$").Count == 7 &&
                loc.Contains("The 'agreement' stands.") && loc.Contains("A 'new agreement' - approved at dawn.") &&
                loc.Contains("We will follow") && !loc.Contains("port cranes"), "English localization with normalized text");
            p.Language = "russian";
            Check(StoryEvents.Localization(p).Contains("Будем следить"), "project controls news language");
            p.Events.Items.Reverse();
            p.Events.Items[1].Focus = 2;
            var persisted = Plan.Json().Deserialize<Plan>(Plan.Json().Serialize(p));
            StoryEvents.Validate(persisted);
            Check(StoryEvents.Trigger(persisted, 1) == "country_event = { id = ff_story_usa.1 hours = 1 }\nnews_event = { id = ff_story_usa.2 hours = 2 }",
                "stable IDs and order on shared focus");
            p.Events.Items.Insert(0, Entry(false, 4, "none"));
            StoryEvents.Validate(p);
            Check(p.Events.Items[0].Slot == 3 && p.Events.Items[1].Slot == 2 && p.Events.Items[2].Slot == 1, "slot preservation on insert");

            p = Scenario();
            p.Events.Items[0].Photo = Fixture(false);
            p.Events.Items[1].Photo = Fixture(true);
            string art = Path.Combine(spool, "story-pictures");
            StoryEvents.Write(p, art);
            CheckTexture(art, 1, 210, 176);
            CheckTexture(art, 2, 397, 153);
            string gfx = File.ReadAllText(Path.Combine(art, StoryEvents.PictureFile));
            script = File.ReadAllText(Path.Combine(art, StoryEvents.EventFile));
            for (int i = 1; i <= 2; i++)
            {
                Check(gfx.Contains(StoryEvents.Texture(i).Replace('\\', '/')) && gfx.Contains("GFX_FF_USA_story_" + i) &&
                    script.Contains("picture = GFX_FF_USA_story_" + i), "custom picture registration");
            }
            Check(Directory.GetFiles(art, "*", SearchOption.AllDirectories).All(f => StoryEvents.SafePath(f.Substring(art.Length + 1))), "manifest paths");
            foreach (var bad in new[] { null, "events/ff_story_events.txt", @"events\other.txt", @"gfx\event_pictures\FocusForge\ff_story_0.dds",
                StoryEvents.Texture(1) + "\n", @"..\events\ff_story_events.txt", @"gfx\event_pictures\FocusForge\ff_story_9.dds" })
                Check(!StoryEvents.SafePath(bad), "path allowlist");
            RoundTrip(spool, p);
            p.Events.Disabled = true;
            string off = Path.Combine(spool, "story-disabled");
            StoryEvents.Write(p, off);
            Check(!Directory.Exists(off) && StoryEvents.Trigger(p, 0) == "" && StoryEvents.Localization(p) == "" &&
                p.Events.Items[0].Photo.HasImage, "disable without data loss");
            p.Events = null;
            StoryEvents.Validate(p);
            Check(p.Events.Items.Count == 0, "backwards-compatible defaults");

            p = Scenario();
            var target = p.Events.Items[0];
            target.Focus = 0; Reject(() => StoryEvents.Validate(p));
            target.Focus = 6; Reject(() => StoryEvents.Validate(p));
            target.Focus = 1; target.Desc = new string('a', 701); Reject(() => StoryEvents.Validate(p));
            target.Desc = "valid"; target.Option = "bad } add_political_power = 500"; Reject(() => StoryEvents.Validate(p));
            target.Option = "valid"; target.Effect = "add_stability = 1"; Reject(() => StoryEvents.Validate(p));
            target.Effect = "none"; target.Photo = new MediaArt { Pixels = "not pixels" }; Reject(() => StoryEvents.Validate(p));
            target.Photo = null; target.Slot = p.Events.Items[1].Slot = 4; Reject(() => StoryEvents.Validate(p));
            target.Slot = 0; p.Tag = "USA }"; Reject(() => StoryEvents.Validate(p));
            p.Tag = "USA";
            for (int i = 0; i < 3; i++) p.Events.Items.Add(Entry(false, i + 1, "army"));
            p.Events.Items.Add(Entry(false, 4, "air"));
            Reject(() => StoryEvents.Validate(p));
            p.Events.Items[5].World = true;
            p.Events.Items.Add(Entry(true, 4, "navy"));
            p.Events.Items.Add(Entry(true, 5, "support"));
            StoryEvents.Validate(p);
            Check(p.Events.Items.Select(e => e.Slot).Distinct().Count() == 8, "eight distinct events");
            p.Events.Items.Add(Entry(true, 5, "power"));
            Reject(() => StoryEvents.Validate(p));
            Console.WriteLine("Domestic events, major news, scoped rewards, stable IDs, localization and DDS export OK");
        }
    }
}
