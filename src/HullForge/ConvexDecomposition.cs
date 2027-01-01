using System;
using System.Threading;
using System.Threading.Tasks;
using HullForge.Vhacd;

namespace HullForge
{
    /// <summary>The one-call entry point: a mesh in, convex hulls out, with sensible defaults.</summary>
    public static class ConvexDecomposition
    {
        /// <summary>The decomposer every method here calls into: a <see cref="VhacdDecomposer"/>.</summary>
        public static IConvexDecomposer Default { get; } = new VhacdDecomposer();

        /// <summary>Runs <see cref="Default"/> synchronously on the calling thread.</summary>
        public static DecompositionResult Decompose(TriangleMesh mesh, DecompositionOptions? options = null)
            => Default.Decompose(mesh, options);

        /// <summary>Runs <see cref="Default"/> on the thread pool; does not block the calling thread.</summary>
        public static Task<DecompositionResult> DecomposeAsync(
            TriangleMesh mesh,
            DecompositionOptions? options = null,
            IProgress<DecompositionProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => Task.Run(() => Default.Decompose(mesh, options, progress, cancellationToken), cancellationToken);
    }
}
