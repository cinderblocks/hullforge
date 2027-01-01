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

        /// <summary>Copies <paramref name="positions"/> and <paramref name="triangleIndices"/> into a new mesh.</summary>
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

        /// <summary>Builds a mesh from positions packed as x0,y0,z0,x1,y1,z1,....</summary>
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

        /// <summary>Builds a mesh from double-precision positions packed as x0,y0,z0,x1,y1,z1,...; each is narrowed to <see cref="float"/>.</summary>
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

        /// <summary>The mesh's vertex positions.</summary>
        public ReadOnlyMemory<Vector3> Positions => _positions;

        /// <summary>Triangles into <see cref="Positions"/>, 3 per triangle, counter-clockwise as seen from outside.</summary>
        public ReadOnlyMemory<int> Indices => _indices;

        /// <summary><see cref="Indices"/>' length divided by 3.</summary>
        public int TriangleCount => _indices.Length / 3;

        /// <summary>The mesh's axis-aligned bounds.</summary>
        public BoundingBox Bounds { get; }
    }
}
