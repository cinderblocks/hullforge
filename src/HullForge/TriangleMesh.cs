using System;
using System.Numerics;

namespace HullForge
{
    /// <summary>
    /// An indexed triangle mesh. Immutable: positions and indices are copied in on construction.
    /// Indices are 3 per triangle, counter-clockwise when viewed from outside the surface.
    /// </summary>
    public sealed class TriangleMesh
    {
        private readonly Vector3[] _positions;
        private readonly int[] _indices;

        public TriangleMesh(ReadOnlySpan<Vector3> positions, ReadOnlySpan<int> triangleIndices)
        {
            if (triangleIndices.Length % 3 != 0)
            {
                throw new ArgumentException("Triangle index count must be a multiple of 3.", nameof(triangleIndices));
            }

            _positions = positions.ToArray();
            _indices = triangleIndices.ToArray();
            Bounds = BoundingBox.FromPoints(_positions);
        }

        public static TriangleMesh FromInterleaved(ReadOnlySpan<float> xyz, ReadOnlySpan<int> indices)
        {
            if (xyz.Length % 3 != 0)
            {
                throw new ArgumentException("Interleaved position array length must be a multiple of 3.", nameof(xyz));
            }

            var positions = new Vector3[xyz.Length / 3];
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = new Vector3(xyz[i * 3], xyz[i * 3 + 1], xyz[i * 3 + 2]);
            }

            return new TriangleMesh(positions, indices);
        }

        public static TriangleMesh FromInterleaved(ReadOnlySpan<double> xyz, ReadOnlySpan<int> indices)
        {
            if (xyz.Length % 3 != 0)
            {
                throw new ArgumentException("Interleaved position array length must be a multiple of 3.", nameof(xyz));
            }

            var positions = new Vector3[xyz.Length / 3];
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = new Vector3((float)xyz[i * 3], (float)xyz[i * 3 + 1], (float)xyz[i * 3 + 2]);
            }

            return new TriangleMesh(positions, indices);
        }

        public ReadOnlyMemory<Vector3> Positions => _positions;

        public ReadOnlyMemory<int> Indices => _indices;

        public int TriangleCount => _indices.Length / 3;

        public BoundingBox Bounds { get; }
    }
}
