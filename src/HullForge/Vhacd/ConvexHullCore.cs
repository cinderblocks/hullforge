using System;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    /// <summary>
    /// The double-precision hull-building pipeline behind <see cref="HullForge.ConvexHull.Compute"/>:
    /// run the Jerez builder, drop any vertex no face still references, fix winding so the signed
    /// volume is positive, and compute volume and centroid. Exists so <see cref="VoxelHull"/> can reuse
    /// it for the many convex hulls one decomposition computes internally without converting through
    /// <see cref="System.Numerics.Vector3"/> at every one of them - DESIGN.md section 5's "float to
    /// double conversion happens once, at the boundary" means the *public* hull's vertices, not every
    /// intermediate hull a running decomposition discards after reading its volume.
    /// </summary>
    internal static class ConvexHullCore
    {
        public readonly struct Result
        {
            public readonly Vec3d[] Vertices;
            public readonly int[] Indices; // 3 per triangle, counter-clockwise outward.
            public readonly double Volume;
            public readonly Vec3d Centroid;

            public Result(Vec3d[] vertices, int[] indices, double volume, Vec3d centroid)
            {
                Vertices = vertices;
                Indices = indices;
                Volume = volume;
                Centroid = centroid;
            }
        }

        /// <summary>False for fewer than 4 points, or points that are coincident, collinear, or coplanar - the same conditions <see cref="HullForge.ConvexHull.Compute"/> throws for, left to that caller to turn into an exception with its own message.</summary>
        public static bool TryCompute(ReadOnlySpan<Vec3d> points, int maxVertices, out Result result)
        {
            if (points.Length < 4 || maxVertices < 4)
            {
                result = default;
                return false;
            }

            JerezConvexHull hull = JerezConvexHull.Build(points.ToArray(), distTol: 0.0001, maxVertices);
            if (hull.VertexPool.Count < 4)
            {
                result = default;
                return false;
            }

            var pooledVertices = new Vec3d[hull.VertexPool.Count];
            for (int i = 0; i < pooledVertices.Length; i++)
            {
                pooledVertices[i] = hull.VertexPool[i];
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
            (Vec3d[] vertices, int[] indices) = DropUnreferencedVertices(pooledVertices, pooledIndices);

            double signedVolumeTimesSix = SignedVolumeTimesSix(vertices, indices);
            if (signedVolumeTimesSix < 0)
            {
                FlipWinding(indices);
                signedVolumeTimesSix = -signedVolumeTimesSix;
            }

            double volume = signedVolumeTimesSix / 6.0;
            Vec3d centroid = ComputeVolumetricCentroid(vertices, indices);

            result = new Result(vertices, indices, volume, centroid);
            return true;
        }

        private static (Vec3d[] Vertices, int[] Indices) DropUnreferencedVertices(Vec3d[] vertices, int[] indices)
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

            var compacted = new Vec3d[used];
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

        internal static double SignedVolumeTimesSix(ReadOnlySpan<Vec3d> vertices, ReadOnlySpan<int> indices)
        {
            double sum = 0;
            for (int t = 0; t < indices.Length; t += 3)
            {
                Vec3d v0 = vertices[indices[t]];
                Vec3d v1 = vertices[indices[t + 1]];
                Vec3d v2 = vertices[indices[t + 2]];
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

        /// <summary>Volume and centroid of any closed, consistently-wound mesh (not only a convex hull) - used by <see cref="VhacdDecomposer"/> to measure a hull after rescaling it back out of normalized space, and to measure the original source mesh for its own diagnostic volume.</summary>
        public static (double Volume, Vec3d Centroid) Measure(ReadOnlySpan<Vec3d> vertices, ReadOnlySpan<int> indices)
        {
            double volume = SignedVolumeTimesSix(vertices, indices) / 6.0;
            Vec3d centroid = ComputeVolumetricCentroid(vertices, indices);
            return (volume, centroid);
        }

        private static Vec3d ComputeVolumetricCentroid(ReadOnlySpan<Vec3d> vertices, ReadOnlySpan<int> indices)
        {
            Vec3d reference = vertices[0];
            Vec3d weightedSum = default;
            double volumeSum = 0;

            for (int t = 0; t < indices.Length; t += 3)
            {
                Vec3d a = vertices[indices[t]];
                Vec3d b = vertices[indices[t + 1]];
                Vec3d c = vertices[indices[t + 2]];

                double tetVolume = Vec3d.Dot(a - reference, Vec3d.Cross(b - reference, c - reference)) / 6.0;
                Vec3d tetCentroid = (reference + a + b + c) * 0.25;
                weightedSum += tetCentroid * tetVolume;
                volumeSum += tetVolume;
            }

            return weightedSum / volumeSum;
        }
    }
}
