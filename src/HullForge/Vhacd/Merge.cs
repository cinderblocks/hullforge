using System;
using System.Collections.Generic;
using System.Threading;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). VHACDImpl::PerformConvexDecomposition's merge phase
    // (lines 7461-7714: the cost-matrix / priority-queue / greedy-merge loop) and its helpers
    // ComputeConvexHullVolume, ComputeConcavity, DoFastCost, PerformMergeCostTask,
    // ComputeCombinedConvexHull, ComputeReducedConvexHull, GetHull/RemoveHull, AddCostToPriorityQueue
    // (lines 7307-7911). The cost matrix and the per-merge re-cost loop run through `WorkScheduler`
    // (M7) rather than upstream's own `m_threadPool`/`ThreadPool`, replaced outright per DESIGN.md
    // section 1.4 - see that file's own header for what the replacement guarantees.
    //
    // Deviations from upstream, none of which change which hulls a given input and option set merges
    // into (beyond exact-tie ordering, covered below):
    //  - `std::unordered_map<uint32_t, ConvexHull*> m_hulls` becomes a `SortedDictionary<int, Hull>`.
    //    Upstream iterates this map twice in ways that reach output (the re-cost loop at line 7602 and
    //    the finalization loop at line 7660); `unordered_map`'s own iteration order is not specified and
    //    is exactly what DESIGN.md section 5 rule 2 forbids. A `SortedDictionary` keyed by the same
    //    monotonically-increasing id upstream assigns (`m_meshId`) iterates in creation order instead,
    //    which is also the order upstream's own comment ("since the hulls were moved into the output
    //    list") implies it intended for the final list.
    //  - `std::priority_queue<HullPair>` (a binary heap with no stability guarantee for exactly-equal
    //    concavity values - `operator<` is a strict weak ordering, not a total order) becomes a small
    //    binary min-heap whose comparer breaks a concavity tie on `(idA, idB)` ascending, per DESIGN.md
    //    section 5 rule 2. This can only change which hull gets picked among several with bit-identical
    //    concavity (plausible on deliberately symmetric fixtures); it cannot change whether a merge
    //    happens, since ties are by definition interchangeable by cost.
    //  - `ComputeConcavity` divides by `volumeMesh` (upstream's overall/reference volume) with no zero
    //    guard; a degenerate (zero-volume) reference would produce `NaN`, which corrupts the heap's
    //    ordering silently rather than failing loudly. `Concavity` below returns `+Infinity` instead
    //    (a decisively "never merge this" cost, which is what a meaningless ratio should mean) unless
    //    both the difference and the reference are zero, in which case it returns 0.
    //  - `DoFastCost`'s inflated-AABB overlap test, `ComputeConvexHullVolume`, and the hull-rebuild in
    //    `ComputeReducedConvexHull`/`ComputeCombinedConvexHull` are not reimplemented here: they are
    //    `Bounds3d.Intersects`/`Union`/`Volume()` (`AabbTree.cs`), `ConvexHullCore.Result.Volume` (set
    //    when the hull is built), and `ConvexHullCore.TryCompute`/`ShrinkWrap.Apply` respectively -
    //    VoxelHull and ShrinkWrap already share this machinery, so merging reuses it instead of
    //    recomputing volume or rebuilding hulls through separate code paths.
    //  - `ComputeReducedConvexHull`'s post-merge reduce-and-shrink-wrap step is not here: VhacdDecomposer
    //    already runs that per output hull (same call it uses for every M5 leaf), so merged hulls pass
    //    through the same finalization code unmerged ones always have.
    internal static class Merge
    {
        /// <summary>One hull tracked by the merge engine: its geometry, a stable id (used only to detect a stale queue entry after either side already merged into something else), and an AABB inflated by the same 0.1 ratio upstream's own `DoFastCost` uses.</summary>
        private readonly struct Hull
        {
            public readonly int Id;
            public readonly Vec3d[] Vertices;
            public readonly int[] Indices;
            public readonly double Volume;
            public readonly Vec3d Centroid;
            public readonly Bounds3d InflatedBounds;

            private Hull(int id, Vec3d[] vertices, int[] indices, double volume, Vec3d centroid, Bounds3d inflatedBounds)
            {
                Id = id;
                Vertices = vertices;
                Indices = indices;
                Volume = volume;
                Centroid = centroid;
                InflatedBounds = inflatedBounds;
            }

            public static Hull Create(int id, ConvexHullCore.Result result) => new(
                id, result.Vertices, result.Indices, result.Volume, result.Centroid,
                Bounds3d.FromPoints(result.Vertices).Inflate(0.1));

            public ConvexHullCore.Result ToResult() => new(Vertices, Indices, Volume, Centroid);
        }

        private readonly struct HullPair
        {
            public readonly int IdA;
            public readonly int IdB;
            public readonly double Concavity;

            public HullPair(int idA, int idB, double concavity)
            {
                IdA = idA;
                IdB = idB;
                Concavity = concavity;
            }
        }

        private sealed class HullPairComparer : IComparer<HullPair>
        {
            public static readonly HullPairComparer Instance = new();

            public int Compare(HullPair x, HullPair y)
            {
                int cmp = x.Concavity.CompareTo(y.Concavity);
                if (cmp != 0)
                {
                    return cmp;
                }

                cmp = x.IdA.CompareTo(y.IdA);
                return cmp != 0 ? cmp : x.IdB.CompareTo(y.IdB);
            }
        }

        /// <summary>V-HACD's merge cost: how much the volume grows, relative to <paramref name="referenceVolume"/>, by replacing two hulls of <paramref name="volumeSeparate"/> combined volume with one of <paramref name="volumeCombined"/>.</summary>
        public static double Concavity(double volumeSeparate, double volumeCombined, double referenceVolume)
        {
            double diff = Math.Abs(volumeSeparate - volumeCombined);
            if (referenceVolume <= 0.0)
            {
                return diff <= 0.0 ? 0.0 : double.PositiveInfinity;
            }

            return diff / referenceVolume;
        }

        /// <summary>Repeatedly merges the cheapest pair until at most <paramref name="maxHulls"/> remain (or no pair is left to try). A no-op, returning <paramref name="leaves"/> unchanged, when already within the cap.</summary>
        public static List<ConvexHullCore.Result> ReduceToMaxCount(
            IReadOnlyList<ConvexHullCore.Result> leaves,
            int maxHulls,
            double overallHullVolume,
            int maxDegreeOfParallelism,
            IProgress<DecompositionProgress>? progress,
            CancellationToken cancellationToken)
        {
            if (leaves.Count <= maxHulls)
            {
                return new List<ConvexHullCore.Result>(leaves);
            }

            (SortedDictionary<int, Hull> hulls, BinaryHeap<HullPair> heap, int nextId) =
                BuildInitialCostMatrix(leaves, overallHullVolume, maxDegreeOfParallelism, cancellationToken);

            int startCount = hulls.Count;
            int maxMergeCount = startCount - maxHulls;

            while (hulls.Count > maxHulls)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!TryPopNextValidPair(heap, hulls, out _, out Hull a, out Hull b))
                {
                    break; // the queue ran out before reaching the target - matches upstream's own `!m_hullPairQueue.empty()` guard.
                }

                if (!MergeInto(hulls, heap, ref nextId, a, b, overallHullVolume, maxDegreeOfParallelism, cancellationToken))
                {
                    continue; // degenerate combine (unreachable for two genuine 3D hulls in practice); drop this pair and try the next.
                }

                int merged = startCount - hulls.Count;
                progress?.Report(new DecompositionProgress(
                    DecompositionStage.MergingHulls, merged * 100.0 / maxMergeCount, 70, "Merging convex hulls"));
            }

            return Flatten(hulls);
        }

        /// <summary>Repeatedly merges the cheapest pair while its concavity is at or below <paramref name="maxConcavity"/>, stopping as soon as the cheapest remaining valid pair exceeds it (or none is left).</summary>
        public static List<ConvexHullCore.Result> ReduceByConcavity(
            IReadOnlyList<ConvexHullCore.Result> leaves,
            double maxConcavity,
            double overallHullVolume,
            int maxDegreeOfParallelism,
            CancellationToken cancellationToken)
        {
            (SortedDictionary<int, Hull> hulls, BinaryHeap<HullPair> heap, int nextId) =
                BuildInitialCostMatrix(leaves, overallHullVolume, maxDegreeOfParallelism, cancellationToken);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!TryPopNextValidPair(heap, hulls, out HullPair pair, out Hull a, out Hull b))
                {
                    break;
                }

                if (pair.Concavity > maxConcavity)
                {
                    break; // the heap's own ordering guarantees nothing cheaper remains unprocessed.
                }

                if (!MergeInto(hulls, heap, ref nextId, a, b, overallHullVolume, maxDegreeOfParallelism, cancellationToken))
                {
                    continue;
                }
            }

            return Flatten(hulls);
        }

        private static (SortedDictionary<int, Hull> Hulls, BinaryHeap<HullPair> Heap, int NextId) BuildInitialCostMatrix(
            IReadOnlyList<ConvexHullCore.Result> leaves, double overallHullVolume, int maxDegreeOfParallelism, CancellationToken cancellationToken)
        {
            var hulls = new SortedDictionary<int, Hull>();
            for (int i = 0; i < leaves.Count; i++)
            {
                hulls[i] = Hull.Create(i, leaves[i]);
            }

            // The (i, j) pairs (1 <= i < n, 0 <= j < i) are addressed by a single flat index so
            // WorkScheduler can hand them out one at a time; FlatIndexToPair inverts the same
            // triangular-number enumeration upstream's own nested loop (i from 1.., j from 0..i-1)
            // walks, without ever materializing an O(n^2) array of index pairs (n can be in the
            // thousands, so that array alone would be several megabytes for no reason - only the
            // per-pair cost actually needs to outlive the parallel step, in `costs` below).
            int n = leaves.Count;
            long pairCount = (long)n * (n - 1) / 2;
            if (pairCount > int.MaxValue)
            {
                // WorkScheduler.ForEach takes an int count; n*(n-1)/2 overflows it once n exceeds
                // ~65,536. VhacdDecomposer's own MaxConvexHullFragments (100,000) sits above that, so
                // this is reachable at that safety valve's ceiling, not just a theoretical bound - fail
                // loudly here rather than silently handing WorkScheduler a wrapped-negative count (which
                // would return immediately and leave the cost matrix, and so the merge, silently empty).
                throw new InvalidOperationException(
                    $"Too many hulls to merge ({n}): the cost matrix has {pairCount} pairs, more than WorkScheduler can index.");
            }

            var costs = new HullPair?[pairCount];
            WorkScheduler.ForEach((int)pairCount, k =>
            {
                (int i, int j) = FlatIndexToPair(k);
                costs[k] = ComputePairCost(hulls[i], hulls[j], overallHullVolume);
            }, maxDegreeOfParallelism, cancellationToken);

            var heap = new BinaryHeap<HullPair>(HullPairComparer.Instance);
            foreach (HullPair? cost in costs)
            {
                if (cost is HullPair pair)
                {
                    heap.Push(pair);
                }
            }

            return (hulls, heap, n);
        }

        /// <summary>Inverts the enumeration "i = 1, 2, 3, ...; for each i, j = 0..i-1" that assigns flat index <paramref name="k"/> to pair (i, j) - i.e. the largest i with i*(i-1)/2 &lt;= k, and j = k - i*(i-1)/2.</summary>
        private static (int I, int J) FlatIndexToPair(long k)
        {
            long i = (long)((1 + Math.Sqrt(1 + 8.0 * k)) / 2);
            while (i * (i - 1) / 2 > k) i--;
            while ((i + 1) * i / 2 <= k) i++;
            long j = k - i * (i - 1) / 2;
            return ((int)i, (int)j);
        }

        private static bool TryPopNextValidPair(
            BinaryHeap<HullPair> heap, SortedDictionary<int, Hull> hulls, out HullPair pair, out Hull a, out Hull b)
        {
            // It is entirely possible for the queue to hold a pair where either hull already merged
            // into something else; such an entry is simply skipped, same as upstream's own GetHull
            // null check.
            while (heap.Count > 0)
            {
                HullPair candidate = heap.PopMin();
                if (hulls.TryGetValue(candidate.IdA, out Hull ha) && hulls.TryGetValue(candidate.IdB, out Hull hb))
                {
                    pair = candidate;
                    a = ha;
                    b = hb;
                    return true;
                }
            }

            pair = default;
            a = default;
            b = default;
            return false;
        }

        private static bool MergeInto(
            SortedDictionary<int, Hull> hulls, BinaryHeap<HullPair> heap, ref int nextId, Hull a, Hull b,
            double overallHullVolume, int maxDegreeOfParallelism, CancellationToken cancellationToken)
        {
            if (!ConvexHullCore.TryCompute(Concat(a.Vertices, b.Vertices), int.MaxValue, out ConvexHullCore.Result combinedResult))
            {
                return false;
            }

            hulls.Remove(a.Id);
            hulls.Remove(b.Id);

            int id = nextId++;
            Hull combined = Hull.Create(id, combinedResult);

            // SortedDictionary<TKey,>.Values enumerates in ascending key order - creation order - so
            // `remaining[i]` names the same hull on every run regardless of thread count, which is all
            // WorkScheduler's own pre-allocated-slot guarantee needs from its caller.
            var remaining = new Hull[hulls.Count];
            hulls.Values.CopyTo(remaining, 0);

            var costs = new HullPair?[remaining.Length];
            WorkScheduler.ForEach(remaining.Length, i => costs[i] = ComputePairCost(combined, remaining[i], overallHullVolume),
                maxDegreeOfParallelism, cancellationToken);

            foreach (HullPair? cost in costs)
            {
                if (cost is HullPair pair)
                {
                    heap.Push(pair);
                }
            }

            hulls[id] = combined;
            return true;
        }

        private static HullPair? ComputePairCost(Hull a, Hull b, double overallHullVolume)
        {
            if (!a.InflatedBounds.Intersects(b.InflatedBounds))
            {
                // Two hulls whose (inflated) bounds don't even touch can't benefit from an actual
                // combined hull to judge how bad merging them would be: their union's own bounding box
                // volume already stands in for it, without the cost of building one.
                double combinedVolume = a.InflatedBounds.Union(b.InflatedBounds).Volume();
                return new HullPair(a.Id, b.Id, Concavity(a.Volume + b.Volume, combinedVolume, overallHullVolume));
            }

            if (ConvexHullCore.TryCompute(Concat(a.Vertices, b.Vertices), int.MaxValue, out ConvexHullCore.Result combined))
            {
                return new HullPair(a.Id, b.Id, Concavity(a.Volume + b.Volume, combined.Volume, overallHullVolume));
            }

            // The combined point set is degenerate (unreachable for two genuine 3D hulls in practice);
            // returning null means this pair is simply never queued, so these two hulls can never merge
            // with each other, same effect as MergeInto's own fallback.
            return null;
        }

        private static Vec3d[] Concat(Vec3d[] a, Vec3d[] b)
        {
            var result = new Vec3d[a.Length + b.Length];
            Array.Copy(a, result, a.Length);
            Array.Copy(b, 0, result, a.Length, b.Length);
            return result;
        }

        private static List<ConvexHullCore.Result> Flatten(SortedDictionary<int, Hull> hulls)
        {
            var result = new List<ConvexHullCore.Result>(hulls.Count);
            foreach (Hull hull in hulls.Values)
            {
                result.Add(hull.ToResult());
            }

            return result;
        }

        /// <summary>A plain array-backed binary min-heap: none of net481/netstandard2.0's targets have <c>System.Collections.Generic.PriorityQueue</c> (.NET 6+, no polyfill package), and a hand-rolled one also guarantees the same pop order on every target, which that type's own documentation does not.</summary>
        private sealed class BinaryHeap<T>
        {
            private readonly List<T> _items = new();
            private readonly IComparer<T> _comparer;

            public BinaryHeap(IComparer<T> comparer)
            {
                _comparer = comparer;
            }

            public int Count => _items.Count;

            public void Push(T item)
            {
                _items.Add(item);
                SiftUp(_items.Count - 1);
            }

            public T PopMin()
            {
                T root = _items[0];
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _items.RemoveAt(last);
                if (_items.Count > 0)
                {
                    SiftDown(0);
                }

                return root;
            }

            private void SiftUp(int i)
            {
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_comparer.Compare(_items[i], _items[parent]) >= 0)
                    {
                        break;
                    }

                    (_items[i], _items[parent]) = (_items[parent], _items[i]);
                    i = parent;
                }
            }

            private void SiftDown(int i)
            {
                int count = _items.Count;
                while (true)
                {
                    int left = 2 * i + 1, right = 2 * i + 2, smallest = i;
                    if (left < count && _comparer.Compare(_items[left], _items[smallest]) < 0) smallest = left;
                    if (right < count && _comparer.Compare(_items[right], _items[smallest]) < 0) smallest = right;
                    if (smallest == i)
                    {
                        break;
                    }

                    (_items[i], _items[smallest]) = (_items[smallest], _items[i]);
                    i = smallest;
                }
            }
        }
    }
}
