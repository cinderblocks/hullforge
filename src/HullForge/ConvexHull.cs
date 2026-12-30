using System;
using System.Numerics;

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
        /// <paramref name="maxVertices"/> vertices when the exact hull has more.
        /// </summary>
        public static ConvexHull Compute(ReadOnlySpan<Vector3> points, int maxVertices = int.MaxValue)
        {
            throw new NotImplementedException("Ported in milestone M3.");
        }

        /// <summary>
        /// Checks convexity, winding, closure and the Euler characteristic.
        /// </summary>
        public bool TryValidate(out HullValidationError error)
        {
            throw new NotImplementedException("Ported in milestone M3.");
        }
    }
}
