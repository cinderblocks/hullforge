using System;
using System.Collections.Generic;

namespace HullForge.Geometry
{
    /// <summary>Checks a <see cref="TriangleMesh"/> for the problems listed in <see cref="MeshRepairOptions"/>, and repairs them.</summary>
    public static class MeshValidator
    {
        /// <summary>
        /// Reports manifold, flatness, degeneracy and duplicate-vertex findings. Open and non-manifold meshes
        /// are reported, not rejected: decomposition can still proceed, with <see cref="FillMode.Raycast"/>
        /// recommended for a mesh with boundary edges.
        /// </summary>
        public static MeshValidationReport Validate(TriangleMesh mesh)
        {
            throw new NotImplementedException("Implemented in milestone M2.");
        }

        /// <summary>
        /// Returns a mesh with the problems <paramref name="options"/> allows fixed; <paramref name="applied"/>
        /// lists what was done. Throws <see cref="MeshValidationException"/> for a problem <paramref name="options"/>
        /// does not allow fixing, or when fewer than 4 non-coplanar points remain afterward.
        /// </summary>
        public static TriangleMesh Repair(TriangleMesh mesh, MeshRepairOptions options, out IReadOnlyList<MeshDiagnostic> applied)
        {
            throw new NotImplementedException("Implemented in milestone M2.");
        }
    }
}
