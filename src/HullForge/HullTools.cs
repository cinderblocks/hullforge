using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using HullForge.Geometry;
using HullForge.Vhacd;

namespace HullForge
{
    /// <summary>
    /// Operations on already-computed hulls: reducing, combining, and merging a set down to a count or
    /// a concavity threshold. A thin public-facing wrapper over <see cref="HullForge.Vhacd.Merge"/>,
    /// the same engine <see cref="HullForge.Vhacd.VhacdDecomposer"/> uses internally, converting to and
    /// from this assembly's internal double-precision types at the boundary.
    /// </summary>
    public static class HullTools
    {
        /// <summary>
        /// Rebuilds <paramref name="hull"/> capped to <paramref name="maxVertices"/> vertices, or returns
        /// it unchanged if it already has that many or fewer. Unlike the decomposer's own per-leaf
        /// reduction, this has no source mesh to project onto, so it is a plain capped rebuild, not a
        /// shrink wrap.
        /// </summary>
        public static ConvexHull Reduce(ConvexHull hull, int maxVertices)
        {
            if (hull is null)
            {
                throw new ArgumentNullException(nameof(hull));
            }

            if (maxVertices < 4)
            {
                throw new ArgumentOutOfRangeException(nameof(maxVertices), maxVertices, "A convex hull needs at least 4 vertices.");
            }

            if (hull.Vertices.Length <= maxVertices)
            {
                return hull;
            }

            if (!ConvexHullCore.TryCompute(ToVec3d(hull.Vertices.Span), maxVertices, out ConvexHullCore.Result result))
            {
                throw new ArgumentException("The hull's vertices are degenerate; no reduced hull exists.", nameof(hull));
            }

            return ToPublic(result);
        }

        /// <summary>The convex hull of both hulls' vertices together, uncapped.</summary>
        public static ConvexHull Combine(ConvexHull a, ConvexHull b)
        {
            if (a is null)
            {
                throw new ArgumentNullException(nameof(a));
            }

            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            Vec3d[] combined = Concat(ToVec3d(a.Vertices.Span), ToVec3d(b.Vertices.Span));
            if (!ConvexHullCore.TryCompute(combined, int.MaxValue, out ConvexHullCore.Result result))
            {
                throw new ArgumentException("The two hulls' combined vertices are degenerate; no hull exists.", nameof(b));
            }

            return ToPublic(result);
        }

        /// <summary>
        /// Repeatedly merges the cheapest pair, by <see cref="Concavity"/>, until <paramref name="targetCount"/>
        /// hulls remain. The reference volume <see cref="Concavity"/> divides by is the volume of the
        /// convex hull of every input hull's vertices combined - the honest standalone analogue of what
        /// the decomposer's own merge phase uses (the volume of the whole shape before it was ever split
        /// into hulls), since this entry point is not given one directly.
        /// </summary>
        public static IReadOnlyList<ConvexHull> MergeToCount(IReadOnlyList<ConvexHull> hulls, int targetCount, CancellationToken cancellationToken = default)
        {
            if (hulls is null)
            {
                throw new ArgumentNullException(nameof(hulls));
            }

            if (targetCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(targetCount), targetCount, "Must be at least 1.");
            }

            if (hulls.Count <= targetCount)
            {
                return hulls;
            }

            List<ConvexHullCore.Result> leaves = ToCoreResults(hulls);
            double referenceVolume = CombinedVolume(leaves);
            // Sequential: M7's DESIGN.md entry scopes out new API, and HullTools has no
            // MaxDegreeOfParallelism parameter to honor - this is a scope decision, not an oversight.
            List<ConvexHullCore.Result> merged = Merge.ReduceToMaxCount(
                leaves, targetCount, referenceVolume, maxDegreeOfParallelism: 1, progress: null, cancellationToken);
            return ToPublicList(merged);
        }

        /// <summary>Merges pairs whose concavity is at or below <paramref name="maxConcavity"/>, cheapest first. Same reference-volume convention as <see cref="MergeToCount"/>.</summary>
        public static IReadOnlyList<ConvexHull> MergeByConcavity(IReadOnlyList<ConvexHull> hulls, double maxConcavity, CancellationToken cancellationToken = default)
        {
            if (hulls is null)
            {
                throw new ArgumentNullException(nameof(hulls));
            }

            if (hulls.Count < 2)
            {
                return hulls;
            }

            List<ConvexHullCore.Result> leaves = ToCoreResults(hulls);
            double referenceVolume = CombinedVolume(leaves);
            // Sequential, same reasoning as MergeToCount above.
            List<ConvexHullCore.Result> merged = Merge.ReduceByConcavity(
                leaves, maxConcavity, referenceVolume, maxDegreeOfParallelism: 1, cancellationToken);
            return ToPublicList(merged);
        }

        /// <summary>V-HACD's merge cost: how much combining <paramref name="a"/> and <paramref name="b"/> would add relative to <paramref name="referenceVolume"/>. <see cref="double.PositiveInfinity"/> if the two hulls' combined vertices are degenerate (unreachable for two genuine 3D hulls in practice).</summary>
        public static double Concavity(ConvexHull a, ConvexHull b, double referenceVolume)
        {
            if (a is null)
            {
                throw new ArgumentNullException(nameof(a));
            }

            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            Vec3d[] combined = Concat(ToVec3d(a.Vertices.Span), ToVec3d(b.Vertices.Span));
            if (!ConvexHullCore.TryCompute(combined, int.MaxValue, out ConvexHullCore.Result result))
            {
                return double.PositiveInfinity;
            }

            return Merge.Concavity(a.Volume + b.Volume, result.Volume, referenceVolume);
        }

        private static double CombinedVolume(List<ConvexHullCore.Result> leaves)
        {
            int total = 0;
            foreach (ConvexHullCore.Result leaf in leaves)
            {
                total += leaf.Vertices.Length;
            }

            var all = new Vec3d[total];
            int cursor = 0;
            foreach (ConvexHullCore.Result leaf in leaves)
            {
                Array.Copy(leaf.Vertices, 0, all, cursor, leaf.Vertices.Length);
                cursor += leaf.Vertices.Length;
            }

            return ConvexHullCore.TryCompute(all, int.MaxValue, out ConvexHullCore.Result combined) ? combined.Volume : 0.0;
        }

        private static List<ConvexHullCore.Result> ToCoreResults(IReadOnlyList<ConvexHull> hulls)
        {
            var results = new List<ConvexHullCore.Result>(hulls.Count);
            foreach (ConvexHull hull in hulls)
            {
                if (hull is null)
                {
                    throw new ArgumentException("The hull list must not contain null entries.", nameof(hulls));
                }

                results.Add(new ConvexHullCore.Result(
                    ToVec3d(hull.Vertices.Span), hull.Indices.ToArray(), hull.Volume, Vec3d.FromSingle(hull.Centroid)));
            }

            return results;
        }

        private static IReadOnlyList<ConvexHull> ToPublicList(List<ConvexHullCore.Result> results)
        {
            var hulls = new ConvexHull[results.Count];
            for (int i = 0; i < results.Count; i++)
            {
                hulls[i] = ToPublic(results[i]);
            }

            return hulls;
        }

        private static ConvexHull ToPublic(ConvexHullCore.Result result)
        {
            var vertices = new Vector3[result.Vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = result.Vertices[i].ToSingle();
            }

            return new ConvexHull(vertices, result.Indices, result.Volume, result.Centroid.ToSingle());
        }

        private static Vec3d[] ToVec3d(ReadOnlySpan<Vector3> points)
        {
            var result = new Vec3d[points.Length];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = Vec3d.FromSingle(points[i]);
            }

            return result;
        }

        private static Vec3d[] Concat(Vec3d[] a, Vec3d[] b)
        {
            var result = new Vec3d[a.Length + b.Length];
            Array.Copy(a, result, a.Length);
            Array.Copy(b, 0, result, a.Length, b.Length);
            return result;
        }
    }
}
