using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace HullForge.Tests.Fixtures
{
    /// <summary>
    /// Checks a fixture's own construction, independent of anything under test: that a closed mesh
    /// really is closed, with every triangle oriented consistently with its neighbors (so that
    /// HullForge.Geometry.MeshValidator's own undirected edge counts, which cannot see orientation,
    /// are not the only thing standing between a fixture and a broken test).
    /// </summary>
    internal static class MeshTopologyAssertions
    {
        public static void AssertClosedAndConsistentlyOriented(TriangleMesh mesh)
        {
            var indices = mesh.Indices.Span;
            // A ValueTuple key, not a hand-packed long: see the comment on MeshValidator.AddEdge for
            // why a packed-long key is a correctness trap here, not just a style choice.
            var directedEdgeCounts = new Dictionary<(int, int), int>();
            for (int t = 0; t < indices.Length; t += 3)
            {
                int i0 = indices[t], i1 = indices[t + 1], i2 = indices[t + 2];
                AddDirected(directedEdgeCounts, i0, i1);
                AddDirected(directedEdgeCounts, i1, i2);
                AddDirected(directedEdgeCounts, i2, i0);
            }

            // Plain conditionals, not Assert.That, inside this loop: a closed mesh can have hundreds
            // of thousands of directed edges, and NUnit's constraint overhead per call is not meant
            // for a loop that size.
            int repeated = 0;
            int unmatched = 0;
            foreach (var entry in directedEdgeCounts)
            {
                if (entry.Value != 1)
                {
                    repeated++;
                    continue;
                }

                var reverseKey = Reverse(entry.Key);
                if (!directedEdgeCounts.TryGetValue(reverseKey, out int reverseCount) || reverseCount != 1)
                {
                    unmatched++;
                }
            }

            Assert.That(repeated, Is.EqualTo(0), "Directed edges used more than once: two triangles traverse them the same way (inconsistent winding).");
            Assert.That(unmatched, Is.EqualTo(0), "Directed edges with no opposite-direction neighbor: a hole or a non-manifold edge.");
        }

        public static void AssertPositiveVolume(TriangleMesh mesh)
        {
            var positions = mesh.Positions.Span;
            var indices = mesh.Indices.Span;
            double volumeTimesSix = 0;
            for (int t = 0; t < indices.Length; t += 3)
            {
                Vector3 v0 = positions[indices[t]], v1 = positions[indices[t + 1]], v2 = positions[indices[t + 2]];
                volumeTimesSix += Vector3.Dot(v0, Vector3.Cross(v1, v2));
            }

            Assert.That(volumeTimesSix, Is.GreaterThan(0), "A mesh with outward-facing triangles has positive signed volume.");
        }

        private static void AddDirected(Dictionary<(int, int), int> counts, int a, int b)
        {
            var key = (a, b);
            counts.TryGetValue(key, out int count);
            counts[key] = count + 1;
        }

        private static (int, int) Reverse((int, int) key) => (key.Item2, key.Item1);
    }
}
