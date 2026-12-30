using System.Collections.Generic;
using System.Numerics;

namespace HullForge.Tests.Fixtures
{
    /// <summary>
    /// Accumulates vertices and triangles for a test fixture. <see cref="Build"/> corrects the whole
    /// mesh's winding in one step if it comes out globally inside-out, so individual face-building
    /// code only has to keep LOCALLY consistent winding (neighbors sharing an edge in opposite
    /// directions), not get every face's absolute outward direction right by construction.
    /// </summary>
    internal sealed class MeshBuilder
    {
        private readonly List<Vector3> _positions = new();
        private readonly List<int> _indices = new();

        public int AddVertex(Vector3 p)
        {
            _positions.Add(p);
            return _positions.Count - 1;
        }

        public void AddTriangle(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        /// <summary>a, b, c, d listed in order around the quad's boundary.</summary>
        public void AddQuad(int a, int b, int c, int d)
        {
            AddTriangle(a, b, c);
            AddTriangle(a, c, d);
        }

        public IReadOnlyList<Vector3> Positions => _positions;

        public TriangleMesh Build(bool fixOutwardWinding = true)
        {
            if (fixOutwardWinding && _indices.Count >= 3)
            {
                double signedVolumeTimesSix = 0;
                for (int t = 0; t < _indices.Count; t += 3)
                {
                    Vector3 v0 = _positions[_indices[t]];
                    Vector3 v1 = _positions[_indices[t + 1]];
                    Vector3 v2 = _positions[_indices[t + 2]];
                    signedVolumeTimesSix += Vector3.Dot(v0, Vector3.Cross(v1, v2));
                }

                if (signedVolumeTimesSix < 0)
                {
                    for (int t = 0; t < _indices.Count; t += 3)
                    {
                        (_indices[t + 1], _indices[t + 2]) = (_indices[t + 2], _indices[t + 1]);
                    }
                }
            }

            return new TriangleMesh(CollectionsToArray(_positions), CollectionsToArray(_indices));
        }

        private static Vector3[] CollectionsToArray(List<Vector3> list) => list.ToArray();

        private static int[] CollectionsToArray(List<int> list) => list.ToArray();
    }
}
