using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using LibreMetaverse.StructuredData;
using LmvHelpers = LibreMetaverse.Helpers;
using LmvVector3 = LibreMetaverse.Vector3;

namespace HullForge.Cli
{
    /// <summary>
    /// Builds and writes a mesh asset's physics_convex block (DESIGN.md section 1.1): Min/Max, BoundingVerts,
    /// HullList, Positions. A minimal, CLI-local equivalent of
    /// <c>HullForge.LibreMetaverse.PhysicsConvexCodec.Encode</c> - this project deliberately does not
    /// reference the adapter (see HullForge.Cli.csproj), so the quantization and OSDMap construction are
    /// written directly here, on top of LibreMetaverse's own Helpers/OSDParser rather than reimplementing
    /// those too.
    /// </summary>
    internal static class PhysicsConvexWriter
    {
        /// <summary>HullList is one byte per hull, so 256 hulls is the hard limit.</summary>
        public const int MaxHulls = 256;

        /// <summary>A hull's point count is stored in one byte, where 0 means 256.</summary>
        public const int MaxVerticesPerHull = 256;

        private const float DegenerateAxisEpsilon = 1e-4f;

        public static void Write(string path, IReadOnlyList<Vector3> baseHull, IReadOnlyList<ConvexHull> hulls)
        {
            // --sl clamps MaxHulls/MaxVerticesPerHull before decomposing, but Merge.ReduceToMaxCount can
            // still exit above its target if the merge queue exhausts first, so a hull set that violates
            // the grid's hard limits is reachable here, not just hypothetical. Catching it here - instead
            // of silently truncating a byte count (256 wraps to 0, which means something) or a hull count -
            // matches PhysicsConvexCodec.Encode's own Validate() call in HullForge.LibreMetaverse.
            if (hulls.Count > MaxHulls)
            {
                throw new InvalidOperationException($"{hulls.Count} hulls exceeds the physics_convex format's {MaxHulls}-hull limit.");
            }

            foreach (ConvexHull hull in hulls)
            {
                if (hull.Vertices.Length > MaxVerticesPerHull)
                {
                    throw new InvalidOperationException($"A hull has {hull.Vertices.Length} vertices, exceeding the physics_convex format's {MaxVerticesPerHull}-vertex-per-hull limit.");
                }
            }

            (Vector3 min, Vector3 max) = ComputeDomain(baseHull, hulls);

            var block = new OSDMap
            {
                ["Min"] = ToLmv(min),
                ["Max"] = ToLmv(max),
                ["BoundingVerts"] = QuantizePoints(baseHull, min, max),
            };

            if (hulls.Count > 0)
            {
                var hullList = new byte[hulls.Count];
                using var positions = new MemoryStream();
                for (int i = 0; i < hulls.Count; i++)
                {
                    ReadOnlyMemory<Vector3> points = hulls[i].Vertices;
                    hullList[i] = (byte)(points.Length == 256 ? 0 : points.Length);
                    byte[] quantized = QuantizePoints(points.ToArray(), min, max);
                    positions.Write(quantized, 0, quantized.Length);
                }

                block["HullList"] = hullList;
                block["Positions"] = positions.ToArray();
            }

            byte[] compressed = LmvHelpers.ZCompressOSD(block);
            File.WriteAllBytes(path, compressed);
        }

        private static (Vector3 Min, Vector3 Max) ComputeDomain(IReadOnlyList<Vector3> baseHull, IReadOnlyList<ConvexHull> hulls)
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            Expand(baseHull, ref min, ref max);
            foreach (ConvexHull hull in hulls)
            {
                Expand(hull.Vertices.ToArray(), ref min, ref max);
            }

            if (max.X - min.X <= 0f) { min.X -= DegenerateAxisEpsilon / 2f; max.X += DegenerateAxisEpsilon / 2f; }
            if (max.Y - min.Y <= 0f) { min.Y -= DegenerateAxisEpsilon / 2f; max.Y += DegenerateAxisEpsilon / 2f; }
            if (max.Z - min.Z <= 0f) { min.Z -= DegenerateAxisEpsilon / 2f; max.Z += DegenerateAxisEpsilon / 2f; }

            return (min, max);
        }

        private static void Expand(IReadOnlyList<Vector3> points, ref Vector3 min, ref Vector3 max)
        {
            foreach (Vector3 p in points)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }

        private static byte[] QuantizePoints(IReadOnlyList<Vector3> points, Vector3 min, Vector3 max)
        {
            var bytes = new byte[points.Count * 6];
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = points[i];
                WriteU16(bytes, i * 6, Quantize(p.X, min.X, max.X));
                WriteU16(bytes, i * 6 + 2, Quantize(p.Y, min.Y, max.Y));
                WriteU16(bytes, i * 6 + 4, Quantize(p.Z, min.Z, max.Z));
            }

            return bytes;
        }

        private static ushort Quantize(float value, float min, float max) => (ushort)(((value - min) / (max - min)) * 65535f);

        private static void WriteU16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        private static LmvVector3 ToLmv(Vector3 v) => new(v.X, v.Y, v.Z);
    }
}
