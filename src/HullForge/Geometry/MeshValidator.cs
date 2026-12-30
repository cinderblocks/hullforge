using System;
using System.Collections.Generic;
using System.Numerics;

namespace HullForge.Geometry
{
    /// <summary>Checks a <see cref="TriangleMesh"/> for the problems listed in <see cref="MeshRepairOptions"/>, and repairs them.</summary>
    public static class MeshValidator
    {
        /// <summary>
        /// Reports manifold, flatness, degeneracy and duplicate-vertex findings. Open and non-manifold meshes
        /// are reported, not rejected: decomposition can still proceed, with <see cref="FillMode.Raycast"/>
        /// recommended for a mesh with boundary edges. The degenerate-triangle count is measured against
        /// <see cref="MeshRepairOptions.Default"/>'s <see cref="MeshRepairOptions.DegenerateAreaFactor"/>; a
        /// caller using a different factor with <see cref="Repair"/> will see a different count there.
        /// </summary>
        public static MeshValidationReport Validate(TriangleMesh mesh)
        {
            if (mesh is null)
            {
                throw new ArgumentNullException(nameof(mesh));
            }

            var positions = mesh.Positions.Span;
            var indices = mesh.Indices.Span;
            var diagnostics = new List<MeshDiagnostic>();

            var nonFiniteVertex = new bool[positions.Length];
            int nonFiniteCount = CountNonFinite(positions, nonFiniteVertex);
            if (nonFiniteCount > 0)
            {
                diagnostics.Add(new MeshDiagnostic(
                    MeshDiagnosticSeverity.Error,
                    "NonFiniteVertex",
                    $"{nonFiniteCount} of {positions.Length} vertices are NaN or infinite."));
            }

            int outOfRange = CountOutOfRange(indices, positions.Length);
            if (outOfRange > 0)
            {
                diagnostics.Add(new MeshDiagnostic(
                    MeshDiagnosticSeverity.Error,
                    "IndexOutOfRange",
                    $"{outOfRange} triangle indices reference a position outside the 0..{positions.Length - 1} range."));
            }

            int degenerateCount = 0;
            var edgeUseCounts = new Dictionary<(int, int), int>();
            for (int t = 0; t < indices.Length - 2; t += 3)
            {
                int i0 = indices[t], i1 = indices[t + 1], i2 = indices[t + 2];
                if (IsOutOfRange(i0, positions.Length) || IsOutOfRange(i1, positions.Length) || IsOutOfRange(i2, positions.Length))
                {
                    continue;
                }

                if (!nonFiniteVertex[i0] && !nonFiniteVertex[i1] && !nonFiniteVertex[i2]
                    && IsDegenerate(positions[i0], positions[i1], positions[i2], MeshRepairOptions.Default.DegenerateAreaFactor))
                {
                    degenerateCount++;
                }

                AddEdge(edgeUseCounts, i0, i1);
                AddEdge(edgeUseCounts, i1, i2);
                AddEdge(edgeUseCounts, i2, i0);
            }

            if (degenerateCount > 0)
            {
                diagnostics.Add(new MeshDiagnostic(
                    MeshDiagnosticSeverity.Warning,
                    "DegenerateTriangle",
                    $"{degenerateCount} triangles are degenerate (near-zero area relative to their longest edge)."));
            }

            int duplicateCount = CountDuplicatePositions(positions);
            if (duplicateCount > 0)
            {
                diagnostics.Add(new MeshDiagnostic(
                    MeshDiagnosticSeverity.Info,
                    "DuplicateVertex",
                    $"{duplicateCount} vertices share a position with an earlier one."));
            }

            int boundaryEdgeCount = 0;
            int nonManifoldEdgeCount = 0;
            foreach (int count in edgeUseCounts.Values)
            {
                if (count == 1) boundaryEdgeCount++;
                else if (count > 2) nonManifoldEdgeCount++;
            }

            if (boundaryEdgeCount > 0)
            {
                diagnostics.Add(new MeshDiagnostic(
                    MeshDiagnosticSeverity.Info,
                    "OpenMesh",
                    $"{boundaryEdgeCount} boundary edges found; {nameof(FillMode)}.{nameof(FillMode.Raycast)} is recommended for an open mesh."));
            }

            if (nonManifoldEdgeCount > 0)
            {
                diagnostics.Add(new MeshDiagnostic(
                    MeshDiagnosticSeverity.Warning,
                    "NonManifoldEdge",
                    $"{nonManifoldEdgeCount} edges are shared by more than two triangles."));
            }

            bool isClosed = boundaryEdgeCount == 0 && nonManifoldEdgeCount == 0;
            return new MeshValidationReport(diagnostics, boundaryEdgeCount, nonManifoldEdgeCount, isClosed);
        }

        /// <summary>
        /// Returns a mesh with the problems <paramref name="options"/> allows fixed; <paramref name="applied"/>
        /// lists what was done. Throws <see cref="MeshValidationException"/> for a problem <paramref name="options"/>
        /// does not allow fixing, or when fewer than 4 non-coplanar points remain afterward.
        /// </summary>
        public static TriangleMesh Repair(TriangleMesh mesh, MeshRepairOptions options, out IReadOnlyList<MeshDiagnostic> applied)
        {
            if (mesh is null)
            {
                throw new ArgumentNullException(nameof(mesh));
            }

            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var positions = mesh.Positions.Span;
            var indices = mesh.Indices.Span;

            if (options.ValidateIndices)
            {
                int outOfRange = CountOutOfRange(indices, positions.Length);
                if (outOfRange > 0)
                {
                    string message = $"{outOfRange} triangle indices reference a position outside the 0..{positions.Length - 1} range.";
                    throw new MeshValidationException(
                        message,
                        new[] { new MeshDiagnostic(MeshDiagnosticSeverity.Error, "IndexOutOfRange", message) });
                }
            }

            var nonFiniteVertex = new bool[positions.Length];
            int nonFiniteCount = CountNonFinite(positions, nonFiniteVertex);
            if (nonFiniteCount > 0 && !options.RemoveNonFinite)
            {
                string message = $"{nonFiniteCount} vertices are NaN or infinite, and {nameof(MeshRepairOptions.RemoveNonFinite)} is false.";
                throw new MeshValidationException(
                    message,
                    new[] { new MeshDiagnostic(MeshDiagnosticSeverity.Error, "NonFiniteVertex", message) });
            }

            int triangleCount = indices.Length / 3;
            var degenerate = new bool[triangleCount];
            int degenerateCount = 0;
            for (int t = 0; t < triangleCount; t++)
            {
                int i0 = indices[t * 3], i1 = indices[t * 3 + 1], i2 = indices[t * 3 + 2];
                if (nonFiniteVertex[i0] || nonFiniteVertex[i1] || nonFiniteVertex[i2])
                {
                    continue; // already accounted for by the non-finite check above
                }

                if (IsDegenerate(positions[i0], positions[i1], positions[i2], options.DegenerateAreaFactor))
                {
                    degenerate[t] = true;
                    degenerateCount++;
                }
            }

            if (degenerateCount > 0 && !options.RemoveDegenerateTriangles)
            {
                string message = $"{degenerateCount} triangles are degenerate, and {nameof(MeshRepairOptions.RemoveDegenerateTriangles)} is false.";
                throw new MeshValidationException(
                    message,
                    new[] { new MeshDiagnostic(MeshDiagnosticSeverity.Error, "DegenerateTriangle", message) });
            }

            var appliedList = new List<MeshDiagnostic>();
            var keptIndices = new List<int>(indices.Length);
            int droppedNonFinite = 0, droppedDegenerate = 0;
            for (int t = 0; t < triangleCount; t++)
            {
                int i0 = indices[t * 3], i1 = indices[t * 3 + 1], i2 = indices[t * 3 + 2];
                if (nonFiniteVertex[i0] || nonFiniteVertex[i1] || nonFiniteVertex[i2])
                {
                    droppedNonFinite++;
                    continue;
                }

                if (degenerate[t])
                {
                    droppedDegenerate++;
                    continue;
                }

                keptIndices.Add(i0);
                keptIndices.Add(i1);
                keptIndices.Add(i2);
            }

            if (droppedNonFinite > 0)
            {
                appliedList.Add(new MeshDiagnostic(MeshDiagnosticSeverity.Info, "NonFiniteVertex", $"Dropped {droppedNonFinite} triangles touching a NaN or infinite vertex."));
            }

            if (droppedDegenerate > 0)
            {
                appliedList.Add(new MeshDiagnostic(MeshDiagnosticSeverity.Info, "DegenerateTriangle", $"Dropped {droppedDegenerate} degenerate triangles."));
            }

            // Weld (optional) and always compact: the final mesh only contains positions its
            // surviving triangles actually reference, in first-use order.
            int[]? weldMap = null;
            int weldedCount = 0;
            if (options.WeldVertices)
            {
                weldMap = BuildWeldMap(positions, out weldedCount);
            }

            if (weldMap != null && weldedCount > 0)
            {
                appliedList.Add(new MeshDiagnostic(MeshDiagnosticSeverity.Info, "DuplicateVertex", $"Welded {weldedCount} duplicate vertices."));
            }

            var compactMap = new Dictionary<int, int>();
            var newPositions = new List<Vector3>();
            var newIndices = new int[keptIndices.Count];
            for (int k = 0; k < keptIndices.Count; k++)
            {
                int original = keptIndices[k];
                int resolved = weldMap != null ? weldMap[original] : original;
                if (!compactMap.TryGetValue(resolved, out int newIndex))
                {
                    newIndex = newPositions.Count;
                    newPositions.Add(positions[resolved]);
                    compactMap[resolved] = newIndex;
                }

                newIndices[k] = newIndex;
            }

            var newPositionsArray = newPositions.ToArray();
            int rank = PointCloudAnalysis.Rank(newPositionsArray);
            if (newIndices.Length == 0 || rank < 3)
            {
                const string message = "Fewer than 4 non-coplanar points remain after repair.";
                throw new MeshValidationException(
                    message,
                    new[] { new MeshDiagnostic(MeshDiagnosticSeverity.Error, "FlatOrEmpty", message) });
            }

            applied = appliedList;
            return new TriangleMesh(newPositionsArray, newIndices);
        }

        private static int CountNonFinite(ReadOnlySpan<Vector3> positions, bool[] nonFiniteVertex)
        {
            int count = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                Vector3 p = positions[i];
                if (!IsFinite(p.X) || !IsFinite(p.Y) || !IsFinite(p.Z))
                {
                    nonFiniteVertex[i] = true;
                    count++;
                }
            }

            return count;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static bool IsOutOfRange(int index, int positionCount) => index < 0 || index >= positionCount;

        private static int CountOutOfRange(ReadOnlySpan<int> indices, int positionCount)
        {
            int count = 0;
            for (int i = 0; i < indices.Length; i++)
            {
                if (IsOutOfRange(indices[i], positionCount))
                {
                    count++;
                }
            }

            return count;
        }

        private static int CountDuplicatePositions(ReadOnlySpan<Vector3> positions)
        {
            var seen = new HashSet<Vector3>();
            int duplicates = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                if (!seen.Add(positions[i]))
                {
                    duplicates++;
                }
            }

            return duplicates;
        }

        /// <summary>
        /// A triangle is degenerate when its area is at most <paramref name="factor"/> times the square
        /// of its own longest edge: scale-invariant, and independent of every other triangle in the mesh.
        /// </summary>
        private static bool IsDegenerate(Vector3 a, Vector3 b, Vector3 c, double factor)
        {
            Vec3d e1 = Vec3d.FromSingle(b) - Vec3d.FromSingle(a);
            Vec3d e2 = Vec3d.FromSingle(c) - Vec3d.FromSingle(a);
            Vec3d e3 = e2 - e1;

            double longestEdgeSq = Math.Max(e1.LengthSquared, Math.Max(e2.LengthSquared, e3.LengthSquared));
            if (longestEdgeSq == 0)
            {
                return true;
            }

            double crossLengthSq = Vec3d.Cross(e1, e2).LengthSquared; // (2*area)^2
            double thresholdSq = 4.0 * factor * factor * longestEdgeSq * longestEdgeSq;
            return crossLengthSq <= thresholdSq;
        }

        private static void AddEdge(Dictionary<(int, int), int> edgeUseCounts, int a, int b)
        {
            // ValueTuple's built-in hash mixes its two values properly; a hand-packed long here
            // (e.g. (long)a << 32 | b) hashes to essentially a^b, which clusters badly whenever many
            // edges share a similar index difference (exactly the case for any structured mesh grid)
            // and can turn this into a near-quadratic Dictionary rather than the O(1) it looks like.
            (int, int) key = a < b ? (a, b) : (b, a);
            edgeUseCounts.TryGetValue(key, out int count);
            edgeUseCounts[key] = count + 1;
        }

        /// <summary>Maps every position's index to the index of the first position at the same value.</summary>
        private static int[] BuildWeldMap(ReadOnlySpan<Vector3> positions, out int weldedCount)
        {
            var firstIndexOf = new Dictionary<Vector3, int>();
            var map = new int[positions.Length];
            weldedCount = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                if (firstIndexOf.TryGetValue(positions[i], out int first))
                {
                    map[i] = first;
                    weldedCount++;
                }
                else
                {
                    firstIndexOf[positions[i]] = i;
                    map[i] = i;
                }
            }

            return map;
        }
    }
}
