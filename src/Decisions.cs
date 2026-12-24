using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Forge
{
    internal sealed class DecisionPack
    {
        public string Title = "";
        public List<Choice> Items = new List<Choice>();
        public List<string> Hidden = new List<string>();
        public List<string> Restored = new List<string>();
        public bool Disabled;
    }

    internal sealed class Choice
    {
        public string Title, Desc, Effect;
        // Unlock and Requires are one-based indices. Zero means no prerequisite.
        public int Power, Cooldown, Requires, Unlock;
    }

    internal static class Decisions
    {
        internal const string CategoryFile = @"common\decisions\categories\ff_categories.txt";
        internal const string ChoiceFile = @"common\decisions\ff_choices.txt";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static readonly string[] Effects = {
            "stability", "war_support", "manpower", "army", "navy", "air", "command", "training", "unity", "mobilize"
        };
        private static string[] Descriptions{ get { return new[] {
            Lang.T("Стабильность +3%","Stability +3%"), Lang.T("Поддержка войны +3%","War support +3%"), Lang.T("Людские ресурсы +4 000","Manpower +4,000"),
            Lang.T("Опыт армии +12","Army experience +12"), Lang.T("Опыт флота +12","Navy experience +12"), Lang.T("Опыт авиации +12","Air experience +12"), Lang.T("Командный ресурс +15","Command power +15"),
            Lang.T("Опыт армии, флота и авиации +5","Army, navy and air experience +5 each"), Lang.T("Стабильность и поддержка войны +2%","Stability and war support +2% each"),
            Lang.T("Людские ресурсы +8 000, стабильность -2%","Manpower +8,000, stability -2%")
        }; } }
        // Executable script always comes from these fixed strings. All model prose is localisation.
        private static readonly string[] Scripts = {
            "add_stability = 0.03", "add_war_support = 0.03", "add_manpower = 4000",
            "army_experience = 12", "navy_experience = 12", "air_experience = 12", "add_command_power = 15",
            "army_experience = 5 navy_experience = 5 air_experience = 5",
            "add_stability = 0.02 add_war_support = 0.02", "add_manpower = 8000 add_stability = -0.02"
        };
        private static readonly string[] Icons = {
            "political_address", "political_rally", "military", "military", "naval", "air", "military",
            "military", "political_discourse", "military"
        };

        public static string Describe(string effect)
        {
            int k = Array.IndexOf(Effects, effect);
            return k < 0 ? Lang.T("Неизвестный эффект","Unknown effect") : Descriptions[k];
        }

        private static bool ValidId(string id)
        {
            return id != null && id.Length <= 160 && Regex.IsMatch(id, @"\A[A-Za-z_][A-Za-z0-9_]*\z");
        }

        public static void Validate(Plan p)
        {
            DecisionPack m = p.Mechanics ?? (p.Mechanics = new DecisionPack());
            if (m.Items == null) m.Items = new List<Choice>();
            if (m.Hidden == null) m.Hidden = new List<string>();
            if (m.Restored == null) m.Restored = new List<string>();
            if (m.Items.Count > 100 || m.Hidden.Count + m.Restored.Count > 100)
                throw new InvalidDataException(Lang.T("Можно добавить до 100 решений и скрыть до 100 элементов.","Add up to 100 decisions and hide up to 100 entries."));
            m.Title = Plan.Clean(m.Title, 80, m.Items.Count == 0);
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < m.Items.Count; i++)
            {
                Choice c = m.Items[i];
                if (c == null || !Effects.Contains(c.Effect))
                    throw new InvalidDataException(Lang.T("Проверьте эффект решения № ","Check the effect for decision #") + (i + 1) + ".");
                c.Title = Plan.Clean(c.Title, 80);
                c.Desc = Plan.Clean(c.Desc, 420);
                if (!titles.Add(c.Title))
                    throw new InvalidDataException(Lang.T("Названия решений должны различаться.","Use distinct decision titles."));
                if (c.Power < 0 || c.Power > 500 || c.Cooldown < 0 || c.Cooldown > 3650)
                    throw new InvalidDataException(Lang.T("Допустимая стоимость решения от 0 до 500 политвласти. Перерыв между повторами до 3650 дней.","A decision can cost 0-500 political power and have a cooldown of up to 3,650 days."));
                if (c.Requires < 0 || c.Requires > i || c.Unlock < 0 || c.Unlock > p.Nodes.Count)
                    throw new InvalidDataException(Lang.T("Для '","For '") + c.Title + Lang.T("' выберите существующий фокус и предыдущее решение либо укажите 0.","', select an existing focus and an earlier decision or enter 0."));
            }
            var proposals = m.Hidden.Concat(m.Restored).ToList();
            if (proposals.Any(id => !ValidId(id)) || proposals.Distinct(StringComparer.OrdinalIgnoreCase).Count() != proposals.Count)
                throw new InvalidDataException(Lang.T("Проверьте список скрываемых решений и категорий.","Check the list of decisions and categories to hide."));
            if (p.Paths > 0 && m.Items.Count(item => item.Unlock > 0) > 1 &&
                m.Items.Any(item => item.Requires > 0 && item.Unlock > 0))
                CheckChains(m.Items, p.LayoutInfo());
        }

        // The entire chain must be achievable on at least one route. Follow only
        // mandatory edges: alternatives in Spot.Any can be satisfied by other routes.
        private static void CheckChains(List<Choice> items, List<Spot> graph)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Requires == 0 || items[i].Unlock == 0) continue;
                var pending = new Stack<int>();
                for (int j = i; j >= 0; j = items[j].Requires - 1)
                    if (items[j].Unlock > 0) pending.Push(items[j].Unlock - 1);
                var seen = new HashSet<int>();
                while (pending.Count > 0)
                {
                    int focus = pending.Pop();
                    if (!seen.Add(focus)) continue;
                    if (graph[focus].Excludes.Any(seen.Contains))
                        throw new InvalidDataException(Lang.T("Решение '","Decision '") + items[i].Title + Lang.T("' требует взаимоисключающих фокусов.","' requires mutually exclusive focuses."));
                    foreach (int parent in graph[focus].All) pending.Push(parent);
                }
            }
        }

        private static string Category(Plan p) { return "FF_" + p.Tag + "_initiatives"; }
        private static string Key(Plan p, int index) { return "FF_" + p.Tag + "_choice_" + index.ToString("D2", Inv); }
        private static string FocusId(Plan p, int index) { return "FF_" + p.Tag + "_" + index.ToString("D2", Inv); }

        public static string Localization(Plan p)
        {
            if (p.Mechanics == null || p.Mechanics.Disabled || p.Mechanics.Items == null || p.Mechanics.Items.Count == 0) return "";
            Validate(p);
            var s = new StringBuilder();
            s.AppendLine(" " + Category(p) + ":0 \"" + p.Mechanics.Title + "\"");
            for (int i = 0; i < p.Mechanics.Items.Count; i++)
            {
                Choice item = p.Mechanics.Items[i];
                string id = Key(p, i + 1);
                s.AppendLine(" " + id + ":0 \"" + item.Title + "\"");
                s.AppendLine(" " + id + "_desc:0 \"" + item.Desc + "\"");
                if (item.Requires > 0)
                    s.AppendLine(" " + id + "_need:0 \"" + (p.English ? "Decision taken - " : "Принято решение - ") + p.Mechanics.Items[item.Requires - 1].Title + "\"");
            }
            return s.ToString();
        }

        public static string Tooltip(Plan p, int zeroBasedFocus)
        {
            if (p.Mechanics == null || p.Mechanics.Disabled || p.Mechanics.Items == null) return "";
            var items = p.Mechanics.Items;
            return String.Join("\n", Enumerable.Range(0, items.Count).Where(i => items[i].Unlock == zeroBasedFocus + 1)
                .Select(i => "unlock_decision_tooltip = " + Key(p, i + 1)));
        }

        public static Dictionary<string, byte[]> Export(Plan p)
        {
            Validate(p);
            if (p.Tag == null || !Countries.All.ContainsKey(p.Tag) || !Regex.IsMatch(p.Tag, @"\A[A-Z]{3}\z"))
                throw new InvalidDataException(Lang.T("Выберите страну для решений.","Choose a country for the decisions."));
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            if (!p.Mechanics.Disabled && p.Mechanics.Items.Count != 0)
            {
                string allowed = "        allowed = { tag = " + p.Tag + " }";
                files[CategoryFile] = Utf8.GetBytes(Category(p) + " = {\n    icon = generic_political_actions\n" +
                    allowed + "\n    visible_when_empty = no\n    priority = 15\n}\n");
                var s = new StringBuilder();
                s.AppendLine(Category(p) + " = {");
                for (int i = 0; i < p.Mechanics.Items.Count; i++)
                {
                    Choice c = p.Mechanics.Items[i];
                    string id = Key(p, i + 1);
                    int k = Array.IndexOf(Effects, c.Effect);
                    s.AppendLine("    " + id + " = {");
                    s.AppendLine("        icon = GFX_decision_generic_" + Icons[k]);
                    s.AppendLine(allowed);
                    s.AppendLine("        priority = " + (100 - i).ToString(Inv));
                    if (c.Unlock > 0)
                        s.AppendLine("        visible = { has_completed_focus = " + FocusId(p, c.Unlock) + " }");
                    if (c.Requires > 0)
                        s.AppendLine("        available = { custom_trigger_tooltip = { tooltip = " + id +
                            "_need has_country_flag = " + Key(p, c.Requires) + "_done } }");
                    s.AppendLine("        cost = " + c.Power.ToString(Inv));
                    s.AppendLine("        fire_only_once = " + (c.Cooldown == 0 ? "yes" : "no"));
                    if (c.Cooldown > 0) s.AppendLine("        days_re_enable = " + c.Cooldown.ToString(Inv));
                    s.AppendLine("        complete_effect = {");
                    s.AppendLine("            " + Scripts[k]);
                    if (p.Mechanics.Items.Any(d => d.Requires == i + 1))
                        s.AppendLine("            hidden_effect = { set_country_flag = " + id + "_done }");
                    s.AppendLine("        }");
                    s.AppendLine("        ai_will_do = { factor = 0 }");
                    s.AppendLine("    }");
                }
                files[ChoiceFile] = Utf8.GetBytes(s.AppendLine("}").ToString());
            }
            if (p.Mechanics.Hidden.Count > 0)
            {
                var hidden = new HashSet<string>(p.Mechanics.Hidden, StringComparer.Ordinal);
                // Re-read local game scripts at export time, even if a cached name list exists.
                foreach (string relative in SourceFiles(p.Tag))
                {
                    string path = Path.Combine(Countries.Game, relative);
                    if (!File.Exists(path)) continue;
                    byte[] data = File.ReadAllBytes(path);
                    string original = Utf8.GetString(data);
                    var hits = Parse(original, IsCategoryFile(relative), p.Tag).Where(x => hidden.Contains(x.Id)).ToList();
                    if (hits.Count == 0) continue;
                    foreach (var hit in hits)
                        if (!hidden.Remove(hit.Id))
                            throw new InvalidDataException(Lang.T("Найден неоднозначный ключ решения ","Ambiguous decision ID ") + hit.Id + ".");
                    files.Add(relative, Utf8.GetBytes(Patch(original, hits, p.Tag)));
                }
                if (hidden.Count != 0)
                    throw new InvalidDataException(Lang.T("Игра не содержит выбранного решения или категории '","The game does not contain the decision or category '") + hidden.First() +
                        Lang.T("'. Проверьте путь к игре и список скрываемых элементов.","'. Check the game path and the list of hidden entries."));
            }
            return files;
        }

        private const string Root = @"common\decisions\";
        private const string Cats = Root + @"categories\";
        private static bool IsCategoryFile(string path) { return path.StartsWith(Cats, StringComparison.Ordinal); }

        // All export names originate here, never from a model response or an imported project.
        private static IEnumerable<string> SourceFiles(string tag)
        {
            yield return Cats + tag + "_decision_categories.txt";
            if (tag == "RAJ") yield return Cats + "RAJ_GOE_decision_categories.txt";
            yield return Cats + "00_decision_categories.txt";
            yield return Root + tag + ".txt";
            if (tag == "MAN" || tag == "CHI") yield return Root + tag + "_decisions.txt";
            if (tag == "RAJ") yield return Root + "RAJ_GOE.txt";
            if (tag == "USA") yield return Root + "MTG_congress.txt";
            yield return Root + "_generic_decisions.txt";
            yield return Root + "political_decisions.txt";
        }

        public static bool SafePath(string relative)
        {
            if (relative == null || relative.Length > 90) return false;
            if (relative == CategoryFile || relative == ChoiceFile || relative == Root + "MTG_congress.txt" ||
                relative == Cats + "00_decision_categories.txt" || relative == Root + "_generic_decisions.txt" ||
                relative == Root + "political_decisions.txt") return true;
            if (!relative.StartsWith(Root, StringComparison.Ordinal)) return false;
            int offset = IsCategoryFile(relative) ? Cats.Length : Root.Length;
            if (relative.Length < offset + 3) return false;
            string tag = relative.Substring(offset, 3);
            if (!Regex.IsMatch(tag, @"\A[A-Z]{3}\z")) return false;
            if (tag == "CON" || tag == "AUX" || tag == "NUL" || tag == "PRN") return false;
            return SourceFiles(tag).Contains(relative, StringComparer.Ordinal);
        }

        private sealed class Entry
        {
            public string Id;
            public int Open, Allowed;
            public bool Invalid;
        }

        private static bool Eligible(string id, string tag)
        {
            if (!ValidId(id) || id.IndexOf("debug", StringComparison.OrdinalIgnoreCase) >= 0 ||
                id.IndexOf("_test_", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (id.Length > 4 && id[3] == '_' && id.Substring(0, 3) != tag &&
                Countries.All.ContainsKey(id.Substring(0, 3))) return false;
            return true;
        }

        // Read only the structural levels we need. Comments and quoted strings may contain
        // braces, fake definitions and escaped quotes. Ignore a structurally broken file.
        private static List<Entry> Parse(string source, bool categories, string tag)
        {
            int depth = 0, target = categories ? 1 : 2;
            string key = "", block = "", group = "";
            var result = new List<Entry>();
            Entry current = null;
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (Char.IsWhiteSpace(c) || c == '\uFEFF') continue;
                if (c == '#')
                {
                    while (i + 1 < source.Length && source[i + 1] != '\n' && source[i + 1] != '\r') i++;
                    continue;
                }
                if (c == '"')
                {
                    while (++i < source.Length && source[i] != '"') if (source[i] == '\\') i++;
                    if (i >= source.Length) return new List<Entry>();
                    key = block = "";
                    continue;
                }
                if (c == '=')
                {
                    block = key;
                    key = "";
                    continue;
                }
                if (c == '{')
                {
                    depth++;
                    if (depth == 1) group = block;
                    if (depth == target && Eligible(group, tag) && Eligible(block, tag))
                        current = new Entry { Id = block, Open = i + 1 };
                    if (depth == target + 1 && current != null && block.Equals("allowed", StringComparison.OrdinalIgnoreCase))
                    {
                        if (current.Allowed != 0) current.Invalid = true;
                        current.Allowed = i + 1;
                    }
                    key = block = "";
                    continue;
                }
                if (c == '}')
                {
                    if (depth == target && current != null)
                    {
                        if (!current.Invalid) result.Add(current);
                        current = null;
                    }
                    if (--depth < 0) return new List<Entry>();
                    key = block = "";
                    continue;
                }
                int first = i;
                while (i + 1 < source.Length && !Char.IsWhiteSpace(source[i + 1]) &&
                    "{}=#\"".IndexOf(source[i + 1]) < 0) i++;
                if (depth == target && current != null && block.Equals("allowed", StringComparison.OrdinalIgnoreCase))
                    current.Invalid = true;
                key = depth <= target ? source.Substring(first, i - first + 1) : "";
                block = "";
            }
            return depth == 0 ? result : new List<Entry>();
        }

        // remove_decision only cancels active instances. A country-scoped exclusion at
        // load time also covers available decisions, targeted decisions and categories.
        private static string Patch(string original, IEnumerable<Entry> hits, string tag)
        {
            var script = new StringBuilder(original);
            string guard = " NOT = { tag = " + tag + " } ";
            foreach (var hit in hits.OrderByDescending(x => x.Open))
            {
                if (hit.Allowed > 0) script.Insert(hit.Allowed, guard);
                else script.Insert(hit.Open, " allowed = {" + guard + "} ");
            }
            return script.ToString();
        }

        // Used by tests with in-memory fixtures rather than bundled game scripts.
        internal static string PatchText(string source, string tag, string id, bool categories)
        {
            var hits = Parse(source, categories, tag).Where(d => d.Id == id).ToList();
            return hits.Count == 1 ? Patch(source, hits, tag) : source;
        }

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, Dictionary<string, string>> Cached =
            new Dictionary<string, Dictionary<string, string>>();
        private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>();
        private static string cacheRoot;
        private static bool cacheEnglish;

        private static void ReadLabels(string root)
        {
            string language = Lang.En ? "english" : "russian";
            var loc = Path.Combine(root, "localisation", language);
            if (!Directory.Exists(loc)) return;
            foreach (var file in Directory.GetFiles(loc, "*decisions*_l_" + language + ".yml"))
            {
                foreach (string line in File.ReadLines(file, Encoding.UTF8))
                {
                    int split = line.IndexOf(':');
                    if (split <= 0) continue;
                    string id = line.Substring(0, split).Trim();
                    if (id.EndsWith("_desc", StringComparison.Ordinal) || id.EndsWith("_tt", StringComparison.Ordinal)) continue;
                    int start = line.IndexOf('"', split), end = line.LastIndexOf('"');
                    if (start < 0 || end <= start + 1 || end - start > 120) continue;
                    string label = line.Substring(start + 1, end - start - 1);
                    if (label.IndexOfAny(new[] {'$', '[', '£', '@', '\\'}) >= 0) continue;
                    Labels[id] = Lang.Clean(Regex.Replace(label, "§.", ""));
                }
            }
        }

        public static Dictionary<string, string> Catalog(string tag)
        {
            var empty = new Dictionary<string, string>();
            if (tag == null || !Countries.All.ContainsKey(tag) || !Regex.IsMatch(tag, @"\A[A-Z]{3}\z")) return empty;
            lock (CacheLock)
            {
                try
                {
                    if (String.IsNullOrEmpty(Countries.Game) || !Directory.Exists(Countries.Game)) return empty;
                    if (cacheRoot != Countries.Game || cacheEnglish != Lang.En)
                    {
                        Cached.Clear();
                        Labels.Clear();
                        ReadLabels(Countries.Game);
                        cacheRoot = Countries.Game;
                        cacheEnglish = Lang.En;
                    }
                    Dictionary<string, string> choices;
                    if (!Cached.TryGetValue(tag, out choices))
                    {
                        choices = new Dictionary<string, string>();
                        var duplicates = new HashSet<string>();
                        foreach (string path in SourceFiles(tag))
                        {
                            string full = Path.Combine(Countries.Game, path);
                            if (!File.Exists(full)) continue;
                            bool category = IsCategoryFile(path);
                            foreach (var hit in Parse(Utf8.GetString(File.ReadAllBytes(full)), category, tag))
                            {
                                if (choices.ContainsKey(hit.Id)) { duplicates.Add(hit.Id); continue; }
                                string text;
                                if (!Labels.TryGetValue(hit.Id, out text)) text = hit.Id;
                                choices.Add(hit.Id, (category ? Lang.T("Категория · ","Category · ") : Lang.T("Решение · ","Decision · ")) + text);
                            }
                        }
                        foreach (string duplicate in duplicates) choices.Remove(duplicate);
                        Cached[tag] = choices;
                    }
                    return new Dictionary<string, string>(choices);
                }
                catch (IOException) { return empty; }
                catch (UnauthorizedAccessException) { return empty; }
                catch (DecoderFallbackException) { return empty; }
            }
        }
    }
}
