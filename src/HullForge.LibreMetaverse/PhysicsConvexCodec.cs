using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using LibreMetaverse.StructuredData;
using LmvHelpers = LibreMetaverse.Helpers;
using LmvVector3 = LibreMetaverse.Vector3;

namespace HullForge.LibreMetaverse
{
    /// <summary>Encodes and decodes a mesh asset's physics_convex block: Min/Max, BoundingVerts, HullList, Positions.</summary>
    public static class PhysicsConvexCodec
    {
        // A flat hull's Min and Max agree on some axis; quantizing against a zero range divides by zero.
        // The viewer's own decoder only falls back to -0.5..0.5 when Min/Max are absent entirely (DESIGN.md
        // section 1.1) and otherwise does not guard a zero range, so the expansion has to happen on encode.
        // The width is arbitrary: every point on a genuinely flat axis quantizes to the same mid-range value
        // regardless of how wide the expanded range is.
        private const float DegenerateAxisEpsilon = 1e-4f;

        /// <summary>
        /// Encodes <paramref name="decomposition"/> as a physics_convex block: Min/Max (the quantization
        /// domain, expanded on any axis where the decomposition is perfectly flat), BoundingVerts, and -
        /// when there is a decomposition, not just a base hull - HullList and Positions.
        /// </summary>
        public static OSDMap Encode(PhysicsDecomposition decomposition)
        {
            if (decomposition is null)
            {
                throw new ArgumentNullException(nameof(decomposition));
            }

            decomposition.Validate();

            (Vector3 min, Vector3 max) = ComputeDomain(decomposition);

            var block = new OSDMap
            {
                ["Min"] = ToLmv(min),
                ["Max"] = ToLmv(max),
                ["BoundingVerts"] = QuantizePoints(decomposition.BaseHull, min, max),
            };

            if (decomposition.Hulls.Count > 0)
            {
                var hullList = new byte[decomposition.Hulls.Count];
                using var positions = new MemoryStream();
                for (int i = 0; i < decomposition.Hulls.Count; i++)
                {
                    IReadOnlyList<Vector3> hull = decomposition.Hulls[i];
                    hullList[i] = (byte)(hull.Count == 256 ? 0 : hull.Count);
                    byte[] quantized = QuantizePoints(hull, min, max);
                    positions.Write(quantized, 0, quantized.Length);
                }

                block["HullList"] = hullList;
                block["Positions"] = positions.ToArray();
            }

            return block;
        }

        /// <summary>
        /// Decodes a physics_convex block. Min/Max fall back to -0.5..0.5 when absent, matching the
        /// viewer's own decoder; an absent HullList decodes to a base hull with no further decomposition.
        /// </summary>
        public static PhysicsDecomposition Decode(OSDMap block)
        {
            if (block is null)
            {
                throw new ArgumentNullException(nameof(block));
            }

            Vector3 min = block.ContainsKey("Min") ? FromLmv(block["Min"]) : new Vector3(-0.5f, -0.5f, -0.5f);
            Vector3 max = block.ContainsKey("Max") ? FromLmv(block["Max"]) : new Vector3(0.5f, 0.5f, 0.5f);

            IReadOnlyList<Vector3> baseHull = block.ContainsKey("BoundingVerts")
                ? DequantizePoints(block["BoundingVerts"], min, max)
                : Array.Empty<Vector3>();

            var hulls = new List<IReadOnlyList<Vector3>>();
            if (block.ContainsKey("HullList"))
            {
                byte[] hullList = block["HullList"];
                byte[] positionBytes = block["Positions"];
                int cursor = 0;
                foreach (byte rawCount in hullList)
                {
                    int count = rawCount == 0 ? 256 : rawCount;
                    int byteLength = count * 6;
                    var slice = new byte[byteLength];
                    Array.Copy(positionBytes, cursor, slice, 0, byteLength);
                    cursor += byteLength;
                    hulls.Add(DequantizePoints(slice, min, max));
                }
            }

            var decomposition = new PhysicsDecomposition(baseHull, hulls);
            decomposition.Validate();
            return decomposition;
        }

        /// <summary>
        /// Replaces the physics_convex part of a mesh asset and recomputes the header's part offsets. Every
        /// other part's bytes are carried through unchanged (they are already compressed on the wire; this
        /// never inflates them) - only physics_convex's bytes and every part's offset can change.
        /// </summary>
        public static byte[] ReplaceInAsset(byte[] meshAsset, OSDMap physicsConvex)
        {
            if (meshAsset is null)
            {
                throw new ArgumentNullException(nameof(meshAsset));
            }

            if (physicsConvex is null)
            {
                throw new ArgumentNullException(nameof(physicsConvex));
            }

            OSDMap header;
            long partsStart;
            using (var stream = new MemoryStream(meshAsset, writable: false))
            {
                // Binary LLSD is self-terminating: deserializing the header from the front of the whole
                // asset consumes exactly its own bytes and leaves the stream positioned at the start of the
                // parts region, which is what every part's offset is relative to (mirrors AssetMesh.Decode).
                header = (OSDMap)OSDParser.DeserializeLLSDBinary(stream);
                partsStart = stream.Position;
            }

            byte[] physicsConvexBytes = LmvHelpers.ZCompressOSD(physicsConvex);

            var partNames = new List<string>();
            var partBytes = new Dictionary<string, byte[]>();

            foreach (string key in header.Keys)
            {
                if (header[key].Type != OSDType.Map)
                {
                    continue; // scalar header metadata (version/creator/date), carried through unchanged below
                }

                var partInfo = (OSDMap)header[key];
                if (!partInfo.TryGetValue("offset", out OSD offsetOsd) || !partInfo.TryGetValue("size", out OSD sizeOsd)
                    || offsetOsd.Type != OSDType.Integer || sizeOsd.Type != OSDType.Integer)
                {
                    continue;
                }

                partNames.Add(key);

                if (key == "physics_convex")
                {
                    partBytes[key] = physicsConvexBytes;
                    continue;
                }

                long offset = offsetOsd.AsInteger();
                long size = sizeOsd.AsInteger();
                if (offset < 0 || size < 0 || partsStart + offset + size > meshAsset.LongLength)
                {
                    throw new ArgumentException($"Mesh asset part '{key}' has an out-of-range offset or size.", nameof(meshAsset));
                }

                var bytes = new byte[size];
                Buffer.BlockCopy(meshAsset, (int)(partsStart + offset), bytes, 0, (int)size);
                partBytes[key] = bytes;
            }

            if (!partBytes.ContainsKey("physics_convex"))
            {
                partNames.Add("physics_convex");
                partBytes["physics_convex"] = physicsConvexBytes;
            }

            var newHeader = new OSDMap();
            foreach (string key in header.Keys)
            {
                if (!partBytes.ContainsKey(key))
                {
                    newHeader[key] = header[key];
                }
            }

            int cursor = 0;
            foreach (string name in partNames)
            {
                byte[] bytes = partBytes[name];
                newHeader[name] = new OSDMap { ["offset"] = cursor, ["size"] = bytes.Length };
                cursor += bytes.Length;
            }

            byte[] headerBytes = OSDParser.SerializeLLSDBinary(newHeader, false);
            var result = new byte[headerBytes.Length + cursor];
            Buffer.BlockCopy(headerBytes, 0, result, 0, headerBytes.Length);

            int writeOffset = headerBytes.Length;
            foreach (string name in partNames)
            {
                byte[] bytes = partBytes[name];
                Buffer.BlockCopy(bytes, 0, result, writeOffset, bytes.Length);
                writeOffset += bytes.Length;
            }

            return result;
        }

        private static (Vector3 Min, Vector3 Max) ComputeDomain(PhysicsDecomposition decomposition)
        {
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            Expand(decomposition.BaseHull, ref min, ref max);
            foreach (IReadOnlyList<Vector3> hull in decomposition.Hulls)
            {
                Expand(hull, ref min, ref max);
            }

            if (max.X - min.X <= 0f)
            {
                min.X -= DegenerateAxisEpsilon / 2f;
                max.X += DegenerateAxisEpsilon / 2f;
            }

            if (max.Y - min.Y <= 0f)
            {
                min.Y -= DegenerateAxisEpsilon / 2f;
                max.Y += DegenerateAxisEpsilon / 2f;
            }

            if (max.Z - min.Z <= 0f)
            {
                min.Z -= DegenerateAxisEpsilon / 2f;
                max.Z += DegenerateAxisEpsilon / 2f;
            }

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

        private static Vector3[] DequantizePoints(byte[] bytes, Vector3 min, Vector3 max)
        {
            int count = bytes.Length / 6;
            var points = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                ushort x = ReadU16(bytes, i * 6);
                ushort y = ReadU16(bytes, i * 6 + 2);
                ushort z = ReadU16(bytes, i * 6 + 4);
                points[i] = new Vector3(Dequantize(x, min.X, max.X), Dequantize(y, min.Y, max.Y), Dequantize(z, min.Z, max.Z));
            }

            return points;
        }

        // DESIGN.md section 1.1's exact formula: truncation, not rounding.
        private static ushort Quantize(float value, float min, float max) => (ushort)(((value - min) / (max - min)) * 65535f);

        private static float Dequantize(ushort value, float min, float max) => value / 65535f * (max - min) + min;

        private static void WriteU16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        private static ushort ReadU16(byte[] buffer, int offset) => (ushort)(buffer[offset] | (buffer[offset + 1] << 8));

        private static LmvVector3 ToLmv(Vector3 v) => new(v.X, v.Y, v.Z);

        private static Vector3 FromLmv(LmvVector3 v) => new(v.X, v.Y, v.Z);
    }
}
