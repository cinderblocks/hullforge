using System.Collections.Generic;

namespace HullForge.Geometry
{
    /// <summary>The findings from <see cref="MeshValidator.Validate"/>. Never thrown; always returned.</summary>
    public sealed class MeshValidationReport
    {
        internal MeshValidationReport(
            IReadOnlyList<MeshDiagnostic> diagnostics,
            int boundaryEdgeCount,
            int nonManifoldEdgeCount,
            bool isClosed)
        {
            Diagnostics = diagnostics;
            BoundaryEdgeCount = boundaryEdgeCount;
            NonManifoldEdgeCount = nonManifoldEdgeCount;
            IsClosed = isClosed;
        }

        /// <summary>Every finding from this validation pass.</summary>
        public IReadOnlyList<MeshDiagnostic> Diagnostics { get; }

        /// <summary>Edges used by exactly one triangle.</summary>
        public int BoundaryEdgeCount { get; }

        /// <summary>Edges used by more than two triangles.</summary>
        public int NonManifoldEdgeCount { get; }

        /// <summary>True when <see cref="BoundaryEdgeCount"/> and <see cref="NonManifoldEdgeCount"/> are both zero.</summary>
        public bool IsClosed { get; }
    }
}
