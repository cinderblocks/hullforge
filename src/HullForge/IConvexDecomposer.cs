using System;
using System.Threading;

namespace HullForge
{
    /// <summary>A convex decomposition algorithm. Implementations are immutable and safe to call from any number of threads at once.</summary>
    public interface IConvexDecomposer
    {
        /// <summary>A short, human-readable name for this algorithm, e.g. "V-HACD".</summary>
        string Name { get; }

        /// <summary>
        /// Decomposes <paramref name="mesh"/> under <paramref name="options"/> (or <see cref="DecompositionOptions.Default"/>).
        /// The same mesh and options produce the same result bit for bit, regardless of thread count or machine.
        /// </summary>
        DecompositionResult Decompose(
            TriangleMesh mesh,
            DecompositionOptions? options = null,
            IProgress<DecompositionProgress>? progress = null,
            CancellationToken cancellationToken = default);
    }
}
