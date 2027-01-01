using System;
using System.Numerics;
using HullForge;

namespace HullForge.Samples
{
    // The exact call sequence README.md's own usage section shows, against concrete mesh data instead
    // of the README's illustrative (undefined) `positions`/`indices` - kept here so that sample, and
    // every signature it touches, actually compiles and runs rather than just reading plausibly.
    internal static class Program
    {
        private static void Main()
        {
            // A plain axis-aligned box: 8 vertices, 12 triangles, counter-clockwise from outside,
            // already convex. The minimal input TriangleMesh accepts.
            Vector3[] positions =
            {
                new(-1, -1, -1), new(1, -1, -1), new(1, 1, -1), new(-1, 1, -1),
                new(-1, -1, 1), new(1, -1, 1), new(1, 1, 1), new(-1, 1, 1),
            };

            int[] indices =
            {
                2, 1, 0, 3, 2, 0,
                7, 2, 3, 7, 6, 2,
                5, 1, 2, 5, 2, 6,
                5, 4, 1, 4, 0, 1,
                4, 6, 7, 4, 5, 6,
                4, 7, 0, 7, 3, 0,
            };

            var mesh = new TriangleMesh(positions, indices);
            DecompositionResult result = ConvexDecomposition.Decompose(mesh);

            Console.WriteLine($"Decomposed {mesh.TriangleCount} triangles into {result.Hulls.Count} convex hull(s).");
            for (int i = 0; i < result.Hulls.Count; i++)
            {
                ConvexHull hull = result.Hulls[i];
                Console.WriteLine($"  Hull {i}: {hull.Vertices.Length} vertices, volume {hull.Volume:F4}");
            }

            Console.WriteLine($"Volume error vs. the source mesh: {result.Statistics.VolumeErrorPercent:F2}%");
        }
    }
}
