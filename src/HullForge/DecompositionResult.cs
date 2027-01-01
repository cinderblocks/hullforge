using System.Collections.Generic;

namespace HullForge
{
    /// <summary>The outcome of one <see cref="IConvexDecomposer.Decompose"/> call.</summary>
    public sealed class DecompositionResult
    {
        /// <summary>Constructs a result directly from its fields.</summary>
        public DecompositionResult(
            IReadOnlyList<ConvexHull> hulls,
            DecompositionStatistics statistics,
            IReadOnlyList<MeshDiagnostic> diagnostics)
        {
            Hulls = hulls;
            Statistics = statistics;
            Diagnostics = diagnostics;
        }

        /// <summary>The hulls the decomposition produced.</summary>
        public IReadOnlyList<ConvexHull> Hulls { get; }

        /// <summary>Measurements from this run.</summary>
        public DecompositionStatistics Statistics { get; }

        /// <summary>Repairs applied to the input, triangles dropped, and other warnings.</summary>
        public IReadOnlyList<MeshDiagnostic> Diagnostics { get; }
    }
}
