using System.Collections.Generic;

namespace HullForge
{
    /// <summary>The outcome of one <see cref="IConvexDecomposer.Decompose"/> call.</summary>
    public sealed class DecompositionResult
    {
        public DecompositionResult(
            IReadOnlyList<ConvexHull> hulls,
            DecompositionStatistics statistics,
            IReadOnlyList<MeshDiagnostic> diagnostics)
        {
            Hulls = hulls;
            Statistics = statistics;
            Diagnostics = diagnostics;
        }

        public IReadOnlyList<ConvexHull> Hulls { get; }

        public DecompositionStatistics Statistics { get; }

        /// <summary>Repairs applied to the input, triangles dropped, and other warnings.</summary>
        public IReadOnlyList<MeshDiagnostic> Diagnostics { get; }
    }
}
