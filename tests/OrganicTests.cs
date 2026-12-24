using System;
using System.Collections.Generic;
using System.Linq;

namespace Forge
{
    internal static class OrganicTests
    {
        private static int cases;
        private static string context;
        private static void Check(bool success, string rule)
        {
            if (!success) throw new Exception("Organic " + context + " - " + rule);
        }

        public static void Run()
        {
            cases = 0;
            foreach (int total in Enumerable.Range(5, 65).Concat(new[] { 75, 80, 90, 120, 175, 300, 641 }))
                foreach (int paths in new[] {2, 3, 4, 6, 12, Math.Min(30, total - 2)}.Distinct().Where(x => x <= total - 2))
                    foreach (int seed in new[] {0, 3, 7746, 9999}) Verify(total, paths, seed);
            Verify(240, 238, 1002);
            Verify(1000, 80, 370);
            Verify(3000, 3, 371);
            foreach (int seed in new[] {0, 1, 142, 7746})
            {
                context = "144/3/" + seed;
                var graph = OrganicLayout.Build(144, 3, seed);
                Check(graph.Where(t => t.Group == 2).Count(t => t.Y == 0) >= 2, "independent industry roots");
                Check(graph.Where(t => t.Group == 3).Count(t => t.Y == 0) >= 2, "independent army roots");
                Check(graph.Any(t => t.All.Count >= 2) && graph.Any(t => t.Any.Count >= 2), "AND and OR");
                Check(graph.Where(t => t.Group == 0).GroupBy(t => t.Y).Max(r => r.Count()) > 4, "political subbranches");
                Check(graph.GroupBy(t => t.Group).Select(g => g.Max(t => t.Y)).Distinct().Count() >= 3, "different depths");
            }
            var sample = OrganicLayout.Build(100, 4, 19);
            var repeat = OrganicLayout.Build(100, 4, 19);
            Check(sample.Zip(repeat, (a, b) => a.Group == b.Group && a.X == b.X && a.Y == b.Y && a.Role == b.Role &&
                a.All.SequenceEqual(b.All) && a.Any.SequenceEqual(b.Any) && a.Excludes.SequenceEqual(b.Excludes)).All(ok => ok), "stable coordinates");
            Check(sample.Zip(OrganicLayout.Build(100, 4, 20), (a, b) => a.X != b.X || a.Y != b.Y).Any(changed => changed), "seed affects shape");
            Console.WriteLine("Organic tree layouts checked: " + cases);
        }

        private static void Verify(int total, int paths, int seed)
        {
            context = total + "/" + paths + "/" + seed;
            cases++;
            List<Spot> graph = OrganicLayout.Build(total, paths, seed);
            Check(graph.Count == total, "exact budget");
            bool full = total - paths >= 7;
            Check(graph.Last().Group == (full ? 5 : 0), "short tree threshold");
            var choices = Layout.Choices(graph);
            Check(choices.Count == paths && choices.All(i => graph[i].Y == 1 && graph[i].Excludes.Count == paths - 1), "early exclusive choices");
            Check(choices.All(i => graph[i].Role.StartsWith(Lang.T("Путь ", "Path ") + i + ". ")), "path identifiers");
            int edge = -3;
            foreach (int group in ColumnOrder.Multi)
            {
                var items = graph.Where(a => a.Group == group).ToArray();
                if (group != 0 && !full) continue;
                Check(items.Length > 0 && items[0].Y == 0, "root missing");
                Check(items.Min(a => a.X) >= edge + 3, "physical group overlap");
                edge = items.Max(a => a.X);
            }

            // In this layout every exclusive split either stays separate or joins via OR.
            // Track the required side of the most recent split for every reachable node.
            int[] side = new int[total], outgoing = new int[total];
            int lastParentX = -1;
            for (int i = 0; i < graph.Count; i++)
            {
                Spot s = graph[i];
                Check(s.X >= 0 && s.Y >= 0 && !String.IsNullOrWhiteSpace(s.Role), "node data");
                Check(Lang.Clean(s.Role) == s.Role, "punctuation");
                Check(s.All.Count == 0 || s.Any.Count == 0, "mixed prerequisites");
                Check(s.Any.Count != 1, "single alternative");
                Check((s.All.Count + s.Any.Count == 0) == (s.Y == 0), "orphan");
                if (i > 0)
                {
                    Spot prev = graph[i - 1];
                    Check(s.Group >= prev.Group && (s.Group != prev.Group || s.Y >= prev.Y), "row order");
                    if (s.Group == prev.Group && s.Y == prev.Y) Check(s.X >= prev.X + 2, "node overlap");
                    else lastParentX = -1;
                }
                int needed = 0;
                foreach (int k in s.All.Concat(s.Any))
                {
                    Check(k >= 0 && k < i && graph[k].Group == s.Group && graph[k].Y + 1 == s.Y, "invalid parent");
                    Check(graph[k].X >= lastParentX, "crossing links");
                    lastParentX = graph[k].X;
                    outgoing[k]++;
                    if (s.All.Count > 0 && side[k] != 0)
                    {
                        Check(needed == 0 || needed == side[k], "requires both mutually exclusive routes");
                        needed = side[k];
                    }
                }
                if (s.Any.Count > 0 && s.Any.All(k => side[k] == side[s.Any[0]])) needed = side[s.Any[0]];
                side[i] = s.Excludes.Count > 0 ? i + 1 : needed;
                foreach (int k in s.Excludes)
                    Check(k != i && graph[k].Excludes.Contains(i) && graph[k].Y == s.Y && graph[k].Group == s.Group, "bad exclusion");
                if (s.Group == 0 && i > 0) Check(side[i] > 0, "political funnel");
            }
            Check(Enumerable.Range(0, graph.Count).Count(i => graph[i].Group == 0 && outgoing[i] == 0) >= paths, "independent endpoints");
        }
    }
}
