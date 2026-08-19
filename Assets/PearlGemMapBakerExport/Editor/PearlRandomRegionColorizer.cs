using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PearlGem.MapBaker
{
    internal static class PearlRandomRegionColorizer
    {
        public static void Apply(List<BallLayoutEntry> pearls, string[] palette, int requestedRegions, int minimumRegionSize, int randomSeed)
        {
            if (pearls == null || pearls.Count == 0 || palette == null || palette.Length == 0) return;
            minimumRegionSize = Mathf.Max(1, minimumRegionSize);
            requestedRegions = Mathf.Max(1, requestedRegions);

            foreach (IGrouping<int, IndexedPearl> layer in pearls
                         .Select((pearl, index) => new IndexedPearl(pearl, index))
                         .Where(item => item.pearl != null)
                         .GroupBy(item => item.pearl.shellIndex))
            {
                List<IndexedPearl> items = layer.ToList();
                int regionCount = Mathf.Clamp(requestedRegions, 1, Mathf.Max(1, items.Count / minimumRegionSize));
                int layerSeed = unchecked(randomSeed * 397 ^ layer.Key * 7919);
                int[] assignments = AssignRegions(items, regionCount, layerSeed);
                assignments = MergeSmallRegions(items, assignments, minimumRegionSize, out regionCount);
                int colorOffset = new System.Random(layerSeed).Next(palette.Length);
                for (int i = 0; i < items.Count; i++)
                    pearls[items[i].index].hexColor = palette[(assignments[i] + colorOffset) % palette.Length];
            }
        }

        private static int[] AssignRegions(List<IndexedPearl> items, int regionCount, int seed)
        {
            var seeds = new int[regionCount];
            seeds[0] = new System.Random(seed).Next(items.Count);
            for (int next = 1; next < regionCount; next++)
            {
                float bestDistance = -1f;
                for (int candidate = 0; candidate < items.Count; candidate++)
                {
                    float nearest = float.MaxValue;
                    for (int existing = 0; existing < next; existing++)
                        nearest = Mathf.Min(nearest, (items[candidate].pearl.localPosition - items[seeds[existing]].pearl.localPosition).sqrMagnitude);
                    if (nearest <= bestDistance) continue;
                    bestDistance = nearest;
                    seeds[next] = candidate;
                }
            }

            var assignments = new int[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                float nearest = float.MaxValue;
                for (int region = 0; region < seeds.Length; region++)
                {
                    float distance = (items[i].pearl.localPosition - items[seeds[region]].pearl.localPosition).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    assignments[i] = region;
                }
            }
            return assignments;
        }

        private static int[] MergeSmallRegions(List<IndexedPearl> items, int[] assignments, int minimumSize, out int regionCount)
        {
            regionCount = assignments.Length == 0 ? 0 : assignments.Max() + 1;
            while (regionCount > 1)
            {
                var counts = new int[regionCount];
                var centers = new Vector3[regionCount];
                for (int i = 0; i < items.Count; i++)
                {
                    counts[assignments[i]]++;
                    centers[assignments[i]] += items[i].pearl.localPosition;
                }
                for (int region = 0; region < regionCount; region++)
                    if (counts[region] > 0) centers[region] /= counts[region];

                int small = -1;
                for (int region = 0; region < regionCount; region++)
                    if (counts[region] < minimumSize && (small < 0 || counts[region] < counts[small])) small = region;
                if (small < 0) break;
                int nearest = Enumerable.Range(0, regionCount).Where(region => region != small && counts[region] > 0)
                    .OrderBy(region => (centers[small] - centers[region]).sqrMagnitude).First();
                for (int i = 0; i < assignments.Length; i++)
                {
                    if (assignments[i] == small) assignments[i] = nearest;
                    if (assignments[i] > small) assignments[i]--;
                }
                regionCount--;
            }
            return assignments;
        }

        private readonly struct IndexedPearl
        {
            public readonly BallLayoutEntry pearl;
            public readonly int index;
            public IndexedPearl(BallLayoutEntry pearl, int index) { this.pearl = pearl; this.index = index; }
        }
    }
}
