using System;
using System.Collections.Generic;
using System.Threading;

namespace HullForge
{
    /// <summary>Operations on already-computed hulls: reducing, combining, and merging a set down to a count or a concavity threshold.</summary>
    public static class HullTools
    {
        public static ConvexHull Reduce(ConvexHull hull, int maxVertices)
        {
            throw new NotImplementedException("Implemented in milestone M6.");
        }

        /// <summary>The convex hull of both hulls' vertices together.</summary>
        public static ConvexHull Combine(ConvexHull a, ConvexHull b)
        {
            throw new NotImplementedException("Implemented in milestone M6.");
        }

        /// <summary>Repeatedly merges the cheapest pair, by <see cref="Concavity"/>, until <paramref name="targetCount"/> hulls remain.</summary>
        public static IReadOnlyList<ConvexHull> MergeToCount(IReadOnlyList<ConvexHull> hulls, int targetCount, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException("Implemented in milestone M6.");
        }

        /// <summary>Merges pairs whose concavity is at or below <paramref name="maxConcavity"/>, cheapest first.</summary>
        public static IReadOnlyList<ConvexHull> MergeByConcavity(IReadOnlyList<ConvexHull> hulls, double maxConcavity, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException("Implemented in milestone M6.");
        }

        /// <summary>V-HACD's merge cost: how much combining <paramref name="a"/> and <paramref name="b"/> would add relative to <paramref name="referenceVolume"/>.</summary>
        public static double Concavity(ConvexHull a, ConvexHull b, double referenceVolume)
        {
            throw new NotImplementedException("Implemented in milestone M6.");
        }
    }
}
