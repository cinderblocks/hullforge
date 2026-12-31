using System;
using System.Collections.Generic;
using System.Numerics;
using HullForge.Geometry;
using HullForge.Vhacd;

namespace HullForge
{
    /// <summary>
    /// A convex polyhedron: every listed vertex lies on the hull, and every triangle in
    /// <see cref="Indices"/> winds counter-clockwise as seen from outside the hull.
    /// </summary>
    public sealed class ConvexHull
    {
        internal ConvexHull(Vector3[] vertices, int[] indices, double volume, Vector3 centroid)
        {
            Vertices = vertices;
            Indices = indices;
            Volume = volume;
            Centroid = centroid;
            Bounds = BoundingBox.FromPoints(vertices);
        }

        public ReadOnlyMemory<Vector3> Vertices { get; }

        public ReadOnlyMemory<int> Indices { get; }

        public double Volume { get; }

        public Vector3 Centroid { get; }

        public BoundingBox Bounds { get; }

        /// <summary>
        /// Computes the convex hull of <paramref name="points"/>, reducing to at most
        /// <paramref name="maxVertices"/> vertices when the exact hull has more. Throws when fewer
        /// than 4 points are given or the points are coincident, collinear, or coplanar, since no
        /// 3D hull exists for those inputs.
        /// </summary>
        public static ConvexHull Compute(ReadOnlySpan<Vector3> points, int maxVertices = int.MaxValue)
        {
            if (maxVertices < 4)
            {
                throw new ArgumentOutOfRangeException(nameof(maxVertices), maxVertices, "A convex hull needs at least 4 vertices.");
            }

            if (points.Length < 4)
            {
                throw new ArgumentException("At least 4 points are required to compute a convex hull.", nameof(points));
            }

            if (PointCloudAnalysis.Rank(points) < 3)
            {
                throw new ArgumentException(
                    "The points are coincident, collinear, or coplanar; no 3D convex hull exists.", nameof(points));
            }

            var cloud = new Vec3d[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                cloud[i] = Vec3d.FromSingle(points[i]);
            }

            JerezConvexHull hull = JerezConvexHull.Build(cloud, distTol: 0.0001, maxVertices);
            if (hull.VertexPool.Count < 4)
            {
                throw new ArgumentException(
                    "The points are coincident, collinear, or coplanar; no 3D convex hull exists.", nameof(points));
            }

            var pooledVertices = new Vector3[hull.VertexPool.Count];
            for (int i = 0; i < pooledVertices.Length; i++)
            {
                pooledVertices[i] = hull.VertexPool[i].ToSingle();
            }

            var pooledIndices = new int[hull.Faces.Count * 3];
            int cursor = 0;
            foreach (ConvexHullFace face in hull.Faces)
            {
                pooledIndices[cursor++] = face.Index[0];
                pooledIndices[cursor++] = face.Index[1];
                pooledIndices[cursor++] = face.Index[2];
            }

            // A point accepted early can later be enclosed as more points are added - it stops being
            // referenced by any face, but the builder's pool never shrinks. Drop anything no face still
            // points to so every returned vertex is actually on the hull, and remap indices to match.
            (Vector3[] vertices, int[] indices) = DropUnreferencedVertices(pooledVertices, pooledIndices);

            double signedVolumeTimesSix = SignedVolumeTimesSix(vertices, indices);
            if (signedVolumeTimesSix < 0)
            {
                FlipWinding(indices);
                signedVolumeTimesSix = -signedVolumeTimesSix;
            }

            double volume = signedVolumeTimesSix / 6.0;
            Vector3 centroid = ComputeVolumetricCentroid(vertices, indices);

            return new ConvexHull(vertices, indices, volume, centroid);
        }

        /// <summary>
        /// Checks convexity, winding, closure and the Euler characteristic.
        /// </summary>
        public bool TryValidate(out HullValidationError error)
        {
            ReadOnlySpan<Vector3> vertices = Vertices.Span;
            ReadOnlySpan<int> indices = Indices.Span;

            if (vertices.Length < 4 || indices.Length < 12)
            {
                error = HullValidationError.TooFewVertices;
                return false;
            }

            var distinctVertices = new HashSet<Vector3>();
            foreach (Vector3 v in vertices)
            {
                if (!distinctVertices.Add(v))
                {
                    error = HullValidationError.DuplicateVertex;
                    return false;
                }
            }

            var directedEdgeCounts = new Dictionary<(int, int), int>();
            for (int t = 0; t < indices.Length; t += 3)
            {
                int ia = indices[t], ib = indices[t + 1], ic = indices[t + 2];
                Vector3 normal = Vector3.Cross(vertices[ib] - vertices[ia], vertices[ic] - vertices[ia]);
                if (normal.LengthSquared() < 1e-20f)
                {
                    error = HullValidationError.DegenerateFace;
                    return false;
                }

                IncrementEdge(directedEdgeCounts, (ia, ib));
                IncrementEdge(directedEdgeCounts, (ib, ic));
                IncrementEdge(directedEdgeCounts, (ic, ia));
            }

            foreach (KeyValuePair<(int, int), int> entry in directedEdgeCounts)
            {
                if (entry.Value != 1)
                {
                    error = HullValidationError.InconsistentWinding;
                    return false;
                }

                (int from, int to) = entry.Key;
                if (!directedEdgeCounts.TryGetValue((to, from), out int reverseCount) || reverseCount != 1)
                {
                    error = HullValidationError.NotClosed;
                    return false;
                }
            }

            int triangleCount = indices.Length / 3;
            int edgeCount = directedEdgeCounts.Count / 2;
            if (vertices.Length - edgeCount + triangleCount != 2)
            {
                // A closed, consistently-wound mesh that still fails Euler's formula is not shaped
                // like a sphere, so it cannot be the boundary of a convex polytope.
                error = HullValidationError.NotConvex;
                return false;
            }

            if (SignedVolumeTimesSix(vertices, indices) <= 0)
            {
                error = HullValidationError.InconsistentWinding;
                return false;
            }

            for (int t = 0; t < indices.Length; t += 3)
            {
                Vector3 a = vertices[indices[t]];
                Vector3 b = vertices[indices[t + 1]];
                Vector3 c = vertices[indices[t + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                normal /= normal.Length();
                float tolerance = (float)Math.Max(1e-5, Bounds.Size.Length() * 1e-5);

                foreach (Vector3 v in vertices)
                {
                    if (Vector3.Dot(normal, v - a) > tolerance)
                    {
                        error = HullValidationError.NotConvex;
                        return false;
                    }
                }
            }

            error = HullValidationError.None;
            return true;
        }

        private static (Vector3[] Vertices, int[] Indices) DropUnreferencedVertices(Vector3[] vertices, int[] indices)
        {
            var remap = new int[vertices.Length];
            for (int i = 0; i < remap.Length; i++)
            {
                remap[i] = -1;
            }

            int used = 0;
            foreach (int index in indices)
            {
                if (remap[index] < 0)
                {
                    remap[index] = used++;
                }
            }

            if (used == vertices.Length)
            {
                return (vertices, indices);
            }

            var compacted = new Vector3[used];
            for (int i = 0; i < vertices.Length; i++)
            {
                if (remap[i] >= 0)
                {
                    compacted[remap[i]] = vertices[i];
                }
            }

            var remappedIndices = new int[indices.Length];
            for (int i = 0; i < indices.Length; i++)
            {
                remappedIndices[i] = remap[indices[i]];
            }

            return (compacted, remappedIndices);
        }

        private static void IncrementEdge(Dictionary<(int, int), int> edges, (int, int) key)
        {
            edges.TryGetValue(key, out int count);
            edges[key] = count + 1;
        }

        private static double SignedVolumeTimesSix(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> indices)
        {
            double sum = 0;
            for (int t = 0; t < indices.Length; t += 3)
            {
                Vec3d v0 = Vec3d.FromSingle(vertices[indices[t]]);
                Vec3d v1 = Vec3d.FromSingle(vertices[indices[t + 1]]);
                Vec3d v2 = Vec3d.FromSingle(vertices[indices[t + 2]]);
                sum += Vec3d.Dot(v0, Vec3d.Cross(v1, v2));
            }

            return sum;
        }

        private static void FlipWinding(int[] indices)
        {
            for (int t = 0; t < indices.Length; t += 3)
            {
                (indices[t + 1], indices[t + 2]) = (indices[t + 2], indices[t + 1]);
            }
        }

        private static Vector3 ComputeVolumetricCentroid(Vector3[] vertices, int[] indices)
        {
            Vec3d reference = Vec3d.FromSingle(vertices[0]);
            Vec3d weightedSum = default;
            double volumeSum = 0;

            for (int t = 0; t < indices.Length; t += 3)
            {
                Vec3d a = Vec3d.FromSingle(vertices[indices[t]]);
                Vec3d b = Vec3d.FromSingle(vertices[indices[t + 1]]);
                Vec3d c = Vec3d.FromSingle(vertices[indices[t + 2]]);

                double tetVolume = Vec3d.Dot(a - reference, Vec3d.Cross(b - reference, c - reference)) / 6.0;
                Vec3d tetCentroid = (reference + a + b + c) * 0.25;
                weightedSum += tetCentroid * tetVolume;
                volumeSum += tetVolume;
            }

            return (weightedSum / volumeSum).ToSingle();
        }
    }
}
