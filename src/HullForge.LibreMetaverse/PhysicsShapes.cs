using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using LibreMetaverse.ImportExport;

namespace HullForge.LibreMetaverse
{
    /// <summary>Builds physics shapes for a Second Life mesh prim, matching the viewer's Analyze and Simplify stages.</summary>
    public static class PhysicsShapes
    {
        /// <summary>All faces of <paramref name="prim"/> as one triangle mesh in the prim's own units.</summary>
        public static TriangleMesh ToTriangleMesh(ModelPrim prim)
        {
            throw new NotImplementedException("Implemented in milestone M9.");
        }

        /// <summary>
        /// The whole-model base hull: a quickhull of <paramref name="mesh"/> capped at
        /// <see cref="MeshPhysicsLimits.MaxVerticesPerHull"/> vertices, or the mesh's bounding box
        /// when the points are coplanar, matching the viewer's own fallback.
        /// </summary>
        public static IReadOnlyList<Vector3> BuildBaseHull(TriangleMesh mesh)
        {
            throw new NotImplementedException("Implemented in milestone M9.");
        }

        public static PhysicsDecomposition Analyze(
            TriangleMesh mesh,
            AnalyzeOptions options,
            IProgress<DecompositionProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException("Implemented in milestone M9.");
        }

        public static PhysicsDecomposition Simplify(PhysicsDecomposition input, SimplifyOptions options, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException("Implemented in milestone M9.");
        }

        public static Task<PhysicsDecomposition> AnalyzeAsync(
            TriangleMesh mesh,
            AnalyzeOptions options,
            IProgress<DecompositionProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => Task.Run(() => Analyze(mesh, options, progress, cancellationToken), cancellationToken);
    }
}
