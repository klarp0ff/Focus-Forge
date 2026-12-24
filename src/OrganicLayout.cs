using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Forge
{
    // Shape 1. Node order is stable across UI languages, desktop sizes and .NET versions.
    // Edges only join consecutive rows. Parallel political routes never converge.
    internal static class OrganicLayout
    {
        private static readonly string[][] Ru = {
            new[] { "аппарат власти", "профсоюзы", "отношения центра и провинций", "судебная реформа", "кадры администрации", "общественная поддержка", "государственная безопасность", "местные выборы", "пресса", "земельный вопрос", "образование", "социальные гарантии" },
            new[] { "региональная угроза", "двусторонние соглашения", "поиск союзников", "дипломатические миссии", "торговые маршруты", "спорная граница", "военное сотрудничество", "гарантии независимости", "поддержка близких движений", "региональная конференция" },
            new[] { "железнодорожный узел", "гражданские предприятия", "запасы сырья", "тяжёлая промышленность", "оружейные заводы", "электрификация", "механизация добычи", "инженерные школы", "серийная сборка", "научные лаборатории", "альтернативное топливо", "защита производства" },
            new[] { "реформа генштаба", "стрелковое оружие", "артиллерия", "бронетехника", "подготовка резервов", "моторизация", "полевые учения", "логистика", "связь и разведка", "военные училища", "доктрина сухопутной войны", "сапёрные подразделения" },
            new[] { "авиазаводы", "новые истребители", "подготовка лётчиков", "бомбардировщики", "аэродромы", "радиолокация", "прикрытие армии", "доктрина воздушной войны", "авиадвигатели", "навигация" },
            new[] { "верфи и доступ к морю", "подводные лодки", "надводные силы", "морская авиация", "подготовка экипажей", "охрана конвоев", "береговая оборона", "ремонт кораблей", "морская разведка", "морская стратегия" }
        };
        private static readonly string[][] En = {
            new[] { "state administration", "trade unions", "relations with the provinces", "judicial reform", "civil service", "public support", "domestic security", "local elections", "the press", "land reform", "education", "social guarantees" },
            new[] { "regional threats", "bilateral treaties", "potential allies", "diplomatic missions", "trade routes", "a disputed border", "military cooperation", "security guarantees", "friendly political movements", "regional conference" },
            new[] { "rail junctions", "civilian industry", "raw materials", "heavy industry", "arms factories", "electrification", "mechanised extraction", "engineering schools", "mass production", "research laboratories", "alternative fuels", "factory protection" },
            new[] { "general staff reform", "small arms", "artillery", "armour", "reserve training", "motorisation", "field exercises", "logistics", "signals and intelligence", "military academies", "land warfare doctrine", "combat engineers" },
            new[] { "aircraft factories", "new fighters", "pilot training", "bombers", "airfields", "radar", "close air support", "air warfare doctrine", "aircraft engines", "navigation" },
            new[] { "shipyards and sea access", "submarines", "surface fleet", "naval aviation", "crew training", "convoy escorts", "coastal defence", "ship repairs", "naval reconnaissance", "naval strategy" }
        };

        // Weighted rounding preserves the exact requested budget and gives each department
        // a start whenever a six-department tree fits. Short variants remain playable.
        private static int[] Allocate(int total, int paths, int seed)
        {
            var n = new int[6];
            if (total - paths < 7) { n[0] = total; return n; }
            n[0] = (int)Math.Min(total - 5L, Math.Max(1L + paths * 2L, (total * (34L + seed % 4) + 50) / 100));
            int[] weight = { 0, 21, 25, 23, 16, 15 };
            int left = total - n[0] - 5;
            for (int j = 1; j < 6; j++) n[j] = 1;
            // Allocate proportional whole parts before distributing the last few nodes.
            int used = 0;
            for (int j = 1; j < 6; j++)
            {
                int add = (int)(left * (long)weight[j] / 100);
                n[j] += add;
                used += add;
            }
            foreach (int j in Enumerable.Range(1, 5).OrderByDescending(j => left * (long)weight[j] % 100).Take(left - used)) n[j]++;
            return n;
        }

        public static List<Spot> Build(int total, int paths, int seed)
        {
            if (paths == 0) return FlexibleLayout.Build(total, paths, seed);
            if (total < 5 || paths < 2 || paths > total - 2 || seed < 0 || seed > 9999)
                throw new InvalidDataException(Lang.T("Проверьте размер дерева и число путей.", "Check the tree size and path count."));
            int[] size = Allocate(total, paths, seed);
            var b = new Builder(total, seed);
            int nextX = 0;
            foreach (int group in ColumnOrder.Multi)
            {
                if (size[group] == 0) continue;
                int first = b.Nodes.Count;
                if (group == 0) b.Politics(size[group], paths);
                else b.Section(group, size[group], 0, -1);
                nextX = b.Align(first, nextX);
            }
            return b.Order();
        }

        private sealed class Builder
        {
            internal readonly List<Spot> Nodes;
            private readonly int seed;
            private uint random;

            internal Builder(int total, int number)
            {
                Nodes = new List<Spot>(total);
                seed = number;
                random = (uint)(number + 1);
            }

            private int Pick(int max)
            {
                random = unchecked(1664525u * random + 1013904223u);
                return (int)((random >> 8) % (uint)max);
            }

            private int Add(int group, int x, int y, string role)
            {
                Nodes.Add(new Spot { Group = group, X = x, Y = y, Role = role });
                return Nodes.Count - 1;
            }

            private void Exclusive(int[] choices)
            {
                foreach (int id in choices)
                    foreach (int other in choices)
                        if (other != id) Nodes[id].Excludes.Add(other);
            }

            // Align from the actual footprint of a department or a single political path.
            internal int Align(int first, int nextX)
            {
                int min = Nodes[first].X, max = min;
                for (int i = first + 1; i < Nodes.Count; i++)
                {
                    min = Math.Min(min, Nodes[i].X);
                    max = Math.Max(max, Nodes[i].X);
                }
                for (int i = first; i < Nodes.Count; i++) Nodes[i].X += nextX - min;
                return nextX + max - min + 3;
            }

            internal void Politics(int count, int paths)
            {
                int start = Add(0, 0, 0, Lang.T("Покажи кризис страны и причину раскола власти.", "Show the domestic crisis that divides the government."));
                int available = count - 1;
                var sizes = new int[paths];
                for (int j = 0; j < paths; j++) sizes[j] = available / paths + (j < available % paths ? 1 : 0);
                if (available / paths >= 5)
                {
                    // Give the requested path extra space without cutting off any alternative.
                    int from = 1 + Pick(paths - 1);
                    int bonus = Math.Max(1, sizes[from] / 5);
                    sizes[from] -= bonus;
                    sizes[0] += bonus;
                }
                var choices = new int[paths];
                int x = 0;
                for (int j = 0; j < paths; j++)
                {
                    choices[j] = Nodes.Count;
                    Section(0, sizes[j], j + 1, start);
                    x = Align(choices[j], x);
                }
                Nodes[start].X = (Nodes[choices[0]].X + Nodes[choices[paths - 1]].X) / 2;
                Exclusive(choices);
            }

            private static string Role(int group, int route, int topic, bool choice, bool rival, bool merge, bool terminal)
            {
                string prefix = route == 0 ? "" : Lang.T("Путь ", "Path ") + route + ". ";
                if (choice)
                    return prefix + (route == 1
                        ? Lang.T("Передай власть сторонникам курса игрока. Назови лидера и политическую силу.", "Put the requested movement in power. Name its leader and political base.")
                        : Lang.T("Передай власть соперникам по отдельному сценарию. Назови лидера и политическую силу.", "Bring a distinct rival to power. Name its leader and political base."));
                if (rival)
                {
                    if (group == 1) return topic == 1
                        ? Lang.T("Выбери самостоятельный курс двусторонних соглашений.", "Pursue an independent policy of bilateral treaties.")
                        : Lang.T("Выбери союз с конкретным блоком вместо нейтралитета.", "Pursue an alliance with a specific bloc.");
                    return topic == 0
                        ? Lang.T("Выбери стратегию подводной войны.", "Adopt submarine warfare as the naval strategy.")
                        : Lang.T("Сделай ставку на ударные надводные силы.", "Prioritise a surface strike fleet.");
                }
                var subjects = (Lang.En ? En : Ru)[group];
                string intro = merge ? Lang.T("Свяжи результаты проектов", "Combine earlier projects") :
                    terminal ? Lang.T("Покажи долгосрочный итог", "Deliver a lasting outcome") :
                    Lang.T("Развей направление", "Develop the programme");
                return prefix + intro + " - " + subjects[topic % subjects.Length] + ".";
            }

            private List<int> Rows(int group, int count, int route)
            {
                var rows = new List<int>();
                // Small budgets still need different silhouettes. Give each route room
                // for a reform, a branch, or a compromise between the two wings.
                if (group == 0 && count >= 4 && count <= 6)
                {
                    int kind = (route + seed - 1) % 3;
                    if (count == 4) return new List<int>(kind == 0 ? new[] {1,2,1} : kind == 1 ? new[] {1,1,2} : new[] {1,3});
                    if (count == 5) return new List<int>(kind == 0 ? new[] {1,2,2} : kind == 1 ? new[] {1,1,2,1} : new[] {1,3,1});
                    return new List<int>(kind == 0 ? new[] {1,2,1,2} : kind == 1 ? new[] {1,1,2,2} : new[] {1,2,3});
                }
                if (group == 2 && count == 5) return new List<int>{ 2,1,2 };
                if (group == 2 && count == 6) return new List<int>{ 2,2,2 };
                if (group == 3 && count == 5) return new List<int>{ 1,3,1 };
                if (group == 3 && count == 6) return new List<int>{ 1,3,2 };
                if (group == 4 && count == 4) return new List<int>{ 1,2,1 };
                if (group == 4 && count == 5) return new List<int>{ 1,1,2,1 };
                bool navalChoice = group == 5 && count >= 4;
                int left = count - (navalChoice ? 2 : 0);
                if (group == 1 && count >= 4)
                {
                    // Two alternative strategies, sometimes with a route-specific mission first.
                    rows.Add(1); rows.Add(2); left -= 3;
                    if (left == 2 || (left >= 5 && Pick(2) == 1)) { rows.Add(2); left -= 2; }
                    if (left > 0) { rows.Add(1); left--; }
                }
                else
                {
                    int roots = group == 2 && count >= 7 ? (count >= 27 ? 3 : 2) :
                        (group == 3 && count >= 15) || (group == 4 && count >= 20) ? 2 : 1;
                    rows.Add(roots); left -= roots;
                }
                int max = Math.Min(8, 3 + count / 12 + (group == 2 ? 1 : 0));
                if (group == 3) max = Math.Min(6, 3 + count / 30);
                if (group == 0 && route % 2 == 0) max = Math.Max(3, max - 1);
                if (group == 4 || group == 5) max = Math.Max(3, max - 1);
                while (left > 0)
                {
                    int prev = rows[rows.Count - 1];
                    int width;
                    if (group == 2 && prev < max && rows.Count < max) width = prev + 1;
                    else if (prev == 1) width = group == 3 || (route > 0 && route % 2 == 0) || Pick(4) == 0 ? 3 : 2;
                    else if (prev >= max) width = prev - 1 - Pick(2);
                    else width = Pick(5) < 3 ? prev + 1 : prev - 1;
                    if (prev > 1 && width < 2 && rows.Count > 1 && rows[rows.Count - 2] == 1) width = 2;
                    width = Math.Max(1, Math.Min(left, width));
                    if (left >= 4 && width == left - 1) width--;
                    else if (left == 3 && width == 2 && (route > 0 || Pick(2) == 0)) width = 3;
                    rows.Add(width);
                    left -= width;
                }
                if (navalChoice) rows.Add(2);
                return rows;
            }

            internal void Section(int group, int count, int route, int head)
            {
                var rows = Rows(group, count, route);
                int[] above = head < 0 ? new int[0] : new[] { head };
                int offset = 0, order = 0;
                bool split = false;
                for (int r = 0; r < rows.Count; r++)
                {
                    int width = rows[r], n = above.Length, begin = 0;
                    bool foreign = group == 1 && count >= 4 && r == 1;
                    bool naval = group == 5 && count >= 4 && r == rows.Count - 1;
                    bool merging = split && width == 1;
                    // Some side projects end early. Narrow the next row toward the continuing side.
                    if (n >= 3 && width < n && !split && (r + group + seed + route) % 3 == 0)
                    {
                        begin = Pick(2);
                        n--;
                        offset = Math.Max(-2, Math.Min(2, offset + (begin == 1 ? 1 : -1)));
                    }
                    else if (n != width && offset != 0 && Pick(2) == 0) offset -= Math.Sign(offset);
                    var current = new int[width];
                    for (int j = 0; j < width; j++)
                    {
                        // Adjacent children share boundary parents, never inverse their order.
                        int lo = begin + j * n / width, hi = begin + ((j + 1) * n + width - 1) / width;
                        if (!split && !naval && n == width && n >= 2 && j == 0 && Pick(3) != 0) hi++;
                        int topic = naval ? j : order + (route > 0 ? (route - 1) * 3 : 0);
                        string role = Role(group, route, topic, route > 0 && r == 0, foreign || naval,
                            hi > lo + 1, r == rows.Count - 1);
                        int id = Add(group, offset + j * 2 - (width - 1), r + (route > 0 ? 1 : 0), role);
                        current[j] = id;
                        bool any = merging || (hi > lo + 1 && (group + seed + route + r + j) % 4 == 1);
                        var links = any ? Nodes[id].Any : Nodes[id].All;
                        for (int k = lo; k < hi; k++) links.Add(above[k]);
                        order++;
                    }
                    if (foreign || naval) Exclusive(current);
                    if (foreign) split = true;
                    if (merging) split = false;
                    above = current;
                }
            }

            // The preview scrolls by row and the model receives numbered IDs in this order.
            internal List<Spot> Order()
            {
                int[] order = Enumerable.Range(0, Nodes.Count).OrderBy(i => Nodes[i].Group)
                    .ThenBy(i => Nodes[i].Y).ThenBy(i => Nodes[i].X).ToArray();
                var map = new int[order.Length];
                for (int i = 0; i < order.Length; i++) map[order[i]] = i;
                var result = new List<Spot>(order.Length);
                foreach (int i in order)
                {
                    var node = Nodes[i];
                    Remap(node.All, map);
                    Remap(node.Any, map);
                    Remap(node.Excludes, map);
                    result.Add(node);
                }
                return result;
            }

            private static void Remap(List<int> refs, int[] map)
            {
                for (int i = 0; i < refs.Count; i++) refs[i] = map[refs[i]];
            }
        }
    }
}
