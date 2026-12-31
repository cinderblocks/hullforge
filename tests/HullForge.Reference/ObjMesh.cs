using System;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace HullForge.Reference
{
    /// <summary>
    /// Reads and writes the small, specific subset of Wavefront OBJ this project's reference fixtures
    /// use: "v x y z" and triangular "f i1 i2 i3" lines only, 1-based indices, no normals, texture
    /// coordinates, materials, or polygon faces. The same files this writes are read both by
    /// <c>tools/reference-vhacd</c> (as native C++ <c>double</c>s) and by <see cref="Load"/> here, so a
    /// C# <see cref="HullForge.TriangleMesh"/> decomposition and a native one start from byte-identical
    /// vertex positions.
    /// </summary>
    public static class ObjMesh
    {
        /// <summary>
        /// Writes every position with "G9", the round-trippable format for <see cref="float"/>: parsing
        /// it back (as a wider <c>double</c> on the C++ side, or as a <see cref="float"/> on the C# side)
        /// recovers the exact original value, so neither side voxelizes a subtly different mesh.
        /// </summary>
        public static void Write(string path, TriangleMesh mesh)
        {
            using var writer = new StreamWriter(path);
            writer.WriteLine($"# {mesh.Positions.Length} vertices, {mesh.TriangleCount} triangles");

            foreach (Vector3 p in mesh.Positions.Span)
            {
                writer.WriteLine(FormattableString.Invariant(
                    $"v {p.X.ToString("G9", CultureInfo.InvariantCulture)} {p.Y.ToString("G9", CultureInfo.InvariantCulture)} {p.Z.ToString("G9", CultureInfo.InvariantCulture)}"));
            }

            ReadOnlySpan<int> indices = mesh.Indices.Span;
            for (int t = 0; t < indices.Length; t += 3)
            {
                writer.WriteLine($"f {indices[t] + 1} {indices[t + 1] + 1} {indices[t + 2] + 1}");
            }
        }

        public static TriangleMesh Load(string path)
        {
            var positions = new System.Collections.Generic.List<Vector3>();
            var indices = new System.Collections.Generic.List<int>();

            foreach (string line in File.ReadLines(path))
            {
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0)
                {
                    continue;
                }

                if (parts[0] == "v")
                {
                    float x = float.Parse(parts[1], CultureInfo.InvariantCulture);
                    float y = float.Parse(parts[2], CultureInfo.InvariantCulture);
                    float z = float.Parse(parts[3], CultureInfo.InvariantCulture);
                    positions.Add(new Vector3(x, y, z));
                }
                else if (parts[0] == "f")
                {
                    if (parts.Length != 4)
                    {
                        throw new NotSupportedException($"Only triangular faces are supported: '{line}'.");
                    }

                    indices.Add(ParseFaceIndex(parts[1]));
                    indices.Add(ParseFaceIndex(parts[2]));
                    indices.Add(ParseFaceIndex(parts[3]));
                }
            }

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }

        private static int ParseFaceIndex(string token)
        {
            // "i" or "i/vt" or "i/vt/vn" - this project's own Write never emits the latter two, but a
            // hand-edited or externally sourced fixture might use them.
            int slash = token.IndexOf('/');
            string indexPart = slash < 0 ? token : token.Substring(0, slash);
            return int.Parse(indexPart, CultureInfo.InvariantCulture) - 1;
        }
    }
}
