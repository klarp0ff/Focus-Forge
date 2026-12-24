using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge
{
    internal partial class Plan
    {
        public EventPack Events = new EventPack();
    }

    internal sealed class EventPack
    {
        public List<StoryEvent> Items = new List<StoryEvent>();
        public bool Disabled;
    }

    internal sealed class StoryEvent
    {
        public bool World;
        // Focus uses the one-based numbering shown to players. Slot is independent
        // of focus and list position so an edit cannot renumber pending events.
        public int Focus, Slot;
        public string Title, Desc, Option, Effect = "none", PhotoQuery = "";
        public MediaArt Photo;
    }

    internal static class StoryEvents
    {
        public const string EventFile = @"events\ff_story_events.txt";
        public const string PictureFile = @"interface\ff_story_pictures.gfx";
        public static readonly string[] Effects = { "none", "power", "stability", "support", "army", "air", "navy" };
        private static readonly string[] Scripts = {
            "", "add_political_power = 25", "add_stability = 0.02", "add_war_support = 0.02",
            "army_experience = 10", "air_experience = 10", "navy_experience = 10"
        };
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        public static string EffectText(string key)
        {
            switch (key)
            {
                case "none": return Lang.T("Без награды", "No reward");
                case "power": return Lang.T("Политическая власть +25", "Political power +25");
                case "stability": return Lang.T("Стабильность +2%", "Stability +2%");
                case "support": return Lang.T("Поддержка войны +2%", "War support +2%");
                case "army": return Lang.T("Опыт армии +10", "Army experience +10");
                case "air": return Lang.T("Опыт авиации +10", "Air experience +10");
                case "navy": return Lang.T("Опыт флота +10", "Navy experience +10");
                default: return Lang.T("Неизвестный эффект", "Unknown effect");
            }
        }

        public static void Validate(Plan p)
        {
            EventPack pack = p.Events ?? (p.Events = new EventPack());
            if (pack.Items == null) pack.Items = new List<StoryEvent>();
            if (pack.Items.Count == 0) return;
            if (pack.Items.Count > 8)
                throw new InvalidDataException(Lang.T("В проекте может быть до восьми событий.", "A project can have up to eight events."));
            Namespace(p);
            var used = new HashSet<int>();
            int world = 0, domestic = 0;
            foreach (StoryEvent entry in pack.Items)
            {
                if (entry == null || p.Nodes == null || entry.Focus < 1 || entry.Focus > p.Nodes.Count)
                    throw new InvalidDataException(Lang.T("Выберите существующий фокус для события.", "Choose an existing focus for the event."));
                if ((entry.World ? ++world : ++domestic) > 4)
                    throw new InvalidDataException(Lang.T("Допустимо до четырёх событий внутри страны и четырёх мировых новостей.", "Choose up to four domestic events and four world news stories."));
                if (entry.Slot < 0 || entry.Slot > 8 || entry.Slot != 0 && !used.Add(entry.Slot))
                    throw new InvalidDataException(Lang.T("Проверьте номера событий в проекте.", "Check the event IDs in the project."));
                if (!Effects.Contains(entry.Effect))
                    throw new InvalidDataException(Lang.T("Неизвестная награда события.", "Unknown event reward."));
                entry.Title = Plan.Clean(entry.Title, 80);
                entry.Desc = Plan.Clean(entry.Desc, 700);
                entry.Option = Plan.Clean(entry.Option, 90);
                entry.PhotoQuery = Plan.Clean(entry.PhotoQuery, 100, true);
                if (entry.Photo != null) entry.Photo.Validate(false);
            }
            // Reserve existing slots first, including entries after a new insert.
            foreach (var item in pack.Items.Where(e => e.Slot == 0))
            {
                item.Slot = Enumerable.Range(1, 8).First(n => !used.Contains(n));
                used.Add(item.Slot);
            }
        }

        private static bool Active(Plan p)
        {
            return p.Events != null && !p.Events.Disabled && p.Events.Items != null && p.Events.Items.Count > 0;
        }

        private static string Namespace(Plan p)
        {
            if (!Regex.IsMatch(p.Tag ?? "", @"\A[A-Z]{3}\z"))
                throw new InvalidDataException(Lang.T("Проверьте код страны события.", "Check the event's country tag."));
            return "ff_story_" + p.Tag.ToLowerInvariant();
        }
        private static string Id(Plan p, StoryEvent item) { return Namespace(p) + "." + item.Slot.ToString(CultureInfo.InvariantCulture); }
        private static string Kind(StoryEvent item) { return item.World ? "news_event" : "country_event"; }
        private static string Sprite(Plan p, StoryEvent item)
        {
            return "GFX_FF_" + p.Tag + "_story_" + item.Slot.ToString(CultureInfo.InvariantCulture);
        }

        public static string Trigger(Plan p, int zeroBasedIndex)
        {
            if (!Active(p)) return "";
            List<StoryEvent> selected = null;
            foreach (var item in p.Events.Items)
            {
                if (item == null) throw new InvalidDataException(Lang.T("Отсутствует событие.", "An event is missing."));
                if (item.Focus != zeroBasedIndex + 1) continue;
                if (item.Slot < 1 || item.Slot > 8) Validate(p);
                if (selected == null) selected = new List<StoryEvent>();
                selected.Add(item);
            }
            if (selected == null) return "";
            var triggers = new List<string>();
            // Stagger reports sharing a single focus. Local dispatches go first.
            foreach (var item in selected.OrderBy(e => e.World))
            {
                triggers.Add(Kind(item) + " = { id = " + Id(p, item) + " hours = " +
                    (triggers.Count + 1).ToString(CultureInfo.InvariantCulture) + " }");
            }
            return string.Join("\n", triggers);
        }

        public static string Localization(Plan p)
        {
            if (!Active(p)) return "";
            Validate(p);
            var lines = new StringBuilder();
            foreach (var item in p.Events.Items)
            {
                string id = Id(p, item);
                lines.AppendLine(" " + id + ".t:0 \"" + item.Title + "\"");
                lines.AppendLine(" " + id + ".d:0 \"" + item.Desc + "\"");
                lines.AppendLine(" " + id + ".a:0 \"" + item.Option + "\"");
                if (item.World) lines.AppendLine(" " + id + ".b:0 \"" + (p.English ?
                    "We will follow these developments." : "Будем следить за развитием событий.") + "\"");
            }
            return lines.ToString();
        }

        public static string Texture(int slot)
        {
            if (slot < 1 || slot > 8) throw new ArgumentOutOfRangeException("slot");
            return @"gfx\event_pictures\FocusForge\ff_story_" + slot.ToString(CultureInfo.InvariantCulture) + ".dds";
        }

        public static bool SafePath(string relative)
        {
            return relative == EventFile || relative == PictureFile ||
                Regex.IsMatch(relative ?? "", @"\Agfx\\event_pictures\\FocusForge\\ff_story_[1-8]\.dds\z");
        }

        // These are sprite references from the installed game. The mod only
        // needs texture files for pictures chosen and saved in this project.
        private static string StockPicture(StoryEvent item, Focus focus)
        {
            string prefix = item.World ? "GFX_news_event_generic_" : "GFX_report_event_generic_";
            switch (focus.Reward)
            {
                case "aviation": case "pilots": case "airbase": case "aircraft": return prefix + "bombers";
                case "navy": case "crews": case "dockyard": case "ships": return prefix + "naval_treaty";
                case "army": case "infantry": case "volunteers": case "mobilize": case "artillery": return prefix + "army";
                case "armor": return prefix + "panzer_attack";
                case "crisis": return prefix + "riot";
                case "strike": return prefix + "strike";
                case "rally": case "resolve": return prefix + "rally";
                case "diplomacy": case "alliance": return prefix + "handshake";
                case "civilian": case "military": case "industry": case "steel": case "infrastructure": return prefix + "factory";
                case "electronics": return prefix + "research_lab";
                default: return prefix + "parliament";
            }
        }

        private static string Destination(string folder, string relative)
        {
            if (!SafePath(relative)) throw new InvalidDataException(Lang.T("Недопустимый путь события.", "Invalid event path."));
            string path = Path.Combine(Path.GetFullPath(folder), relative);
            for (string next = path; next != null; next = Path.GetDirectoryName(next))
            {
                try
                {
                    if ((File.GetAttributes(next) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException(Lang.T("Нельзя записать событие через ссылку.", "Cannot save event files through a symbolic link or junction."));
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
            if (File.Exists(path) || Directory.Exists(path))
                throw new IOException(Lang.T("Файлы событий уже существуют.", "The event files already exist."));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            return path;
        }

        private static void Create(string file, string text)
        {
            using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, Utf8)) writer.Write(text);
        }

        public static void Write(Plan p, string folder)
        {
            if (!Active(p)) return;
            Validate(p);
            string scriptPath = Destination(folder, EventFile);
            var script = new StringBuilder();
            var sprites = new StringBuilder();
            script.AppendLine("add_namespace = " + Namespace(p));
            foreach (var item in p.Events.Items)
            {
                string id = Id(p, item);
                string picture;
                if (item.Photo != null && item.Photo.HasImage)
                {
                    string relative = Texture(item.Slot);
                    item.Photo.Write(Destination(folder, relative), false, item.World);
                    picture = Sprite(p, item);
                    sprites.AppendLine("    spriteType = {");
                    sprites.AppendLine("        name = \"" + picture + "\"");
                    sprites.AppendLine("        texturefile = \"" + relative.Replace('\\', '/') + "\"");
                    sprites.AppendLine("    }");
                }
                else picture = StockPicture(item, p.Nodes[item.Focus - 1]);
                script.AppendLine();
                script.AppendLine(Kind(item) + " = {");
                script.AppendLine("    id = " + id);
                script.AppendLine("    title = " + id + ".t");
                script.AppendLine("    desc = " + id + ".d");
                script.AppendLine("    picture = " + picture);
                script.AppendLine("    is_triggered_only = yes");
                if (item.World) script.AppendLine("    major = yes");
                script.AppendLine("    option = {");
                script.AppendLine("        name = " + id + ".a");
                // A major news event reaches all countries. Only the original
                // focus owner should see the domestic response and earn its reward.
                if (item.World) script.AppendLine("        trigger = { tag = " + p.Tag + " }");
                string effect = Scripts[Array.IndexOf(Effects, item.Effect)];
                if (effect.Length > 0) script.AppendLine("        " + effect);
                script.AppendLine("    }");
                if (item.World)
                {
                    script.AppendLine("    option = {");
                    script.AppendLine("        name = " + id + ".b");
                    script.AppendLine("        trigger = { NOT = { tag = " + p.Tag + " } }");
                    script.AppendLine("    }");
                }
                script.AppendLine("}");
            }
            if (sprites.Length > 0)
                Create(Destination(folder, PictureFile), "spriteTypes = {\r\n" + sprites + "}\r\n");
            Create(scriptPath, script.ToString());
        }
    }
}
