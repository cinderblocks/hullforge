using System;
using System.Collections.Generic;
using System.Numerics;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests.Hulls
{
    [TestFixture]
    public class HullToolsTests
    {
        private static HullForge.ConvexHull Box(Vector3 center) =>
            HullForge.ConvexHull.Compute(MeshFixtures.Box(center: center).Positions.Span);

        [Test]
        public void MergeToCount_of_two_hulls_down_to_one_matches_Combine()
        {
            HullForge.ConvexHull a = Box(new Vector3(-5, 0, 0));
            HullForge.ConvexHull b = Box(new Vector3(5, 0, 0));

            IReadOnlyList<HullForge.ConvexHull> merged = HullTools.MergeToCount(new[] { a, b }, targetCount: 1);
            HullForge.ConvexHull combined = HullTools.Combine(a, b);

            Assert.That(merged.Count, Is.EqualTo(1));
            Assert.That(merged[0].TryValidate(out _), Is.True);
            Assert.That(merged[0].Volume, Is.EqualTo(combined.Volume).Within(1e-6).Percent);
            // Two disjoint boxes can never be merged without adding volume: their convex hull always
            // strictly encloses empty space between them.
            Assert.That(merged[0].Volume, Is.GreaterThan(a.Volume + b.Volume));
        }

        [Test]
        public void MergeToCount_of_three_hulls_down_to_one_matches_the_hull_of_every_vertex()
        {
            Vector3[] centers = { new(-5, 0, 0), new(5, 0, 0), new(0, 5, 0) };
            HullForge.ConvexHull[] hulls = Array.ConvertAll(centers, Box);

            IReadOnlyList<HullForge.ConvexHull> merged = HullTools.MergeToCount(hulls, targetCount: 1);

            var allVertices = new List<Vector3>();
            foreach (Vector3 center in centers)
            {
                allVertices.AddRange(MeshFixtures.Box(center: center).Positions.ToArray());
            }

            HullForge.ConvexHull expected = HullForge.ConvexHull.Compute(allVertices.ToArray());

            Assert.That(merged.Count, Is.EqualTo(1));
            Assert.That(merged[0].Volume, Is.EqualTo(expected.Volume).Within(1e-6).Percent);
        }

        [Test]
        public void MergeToCount_is_a_no_op_when_already_within_the_target()
        {
            HullForge.ConvexHull a = Box(new Vector3(-5, 0, 0));
            HullForge.ConvexHull b = Box(new Vector3(5, 0, 0));

            IReadOnlyList<HullForge.ConvexHull> result = HullTools.MergeToCount(new[] { a, b }, targetCount: 2);

            Assert.That(result.Count, Is.EqualTo(2));
            Assert.That(result[0], Is.SameAs(a));
            Assert.That(result[1], Is.SameAs(b));
        }

        [Test]
        public void MergeByConcavity_with_a_tiny_threshold_merges_nothing()
        {
            HullForge.ConvexHull a = Box(new Vector3(-5, 0, 0));
            HullForge.ConvexHull b = Box(new Vector3(5, 0, 0));

            IReadOnlyList<HullForge.ConvexHull> result = HullTools.MergeByConcavity(new[] { a, b }, maxConcavity: 1e-12);

            Assert.That(result.Count, Is.EqualTo(2));
        }

        [Test]
        public void MergeByConcavity_with_a_huge_threshold_merges_everything()
        {
            HullForge.ConvexHull a = Box(new Vector3(-5, 0, 0));
            HullForge.ConvexHull b = Box(new Vector3(5, 0, 0));

            IReadOnlyList<HullForge.ConvexHull> result = HullTools.MergeByConcavity(new[] { a, b }, maxConcavity: double.MaxValue);

            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result[0].TryValidate(out _), Is.True);
        }

        [Test]
        public void Concavity_of_two_disjoint_hulls_is_positive_and_finite()
        {
            HullForge.ConvexHull a = Box(new Vector3(-5, 0, 0));
            HullForge.ConvexHull b = Box(new Vector3(5, 0, 0));

            double concavity = HullTools.Concavity(a, b, referenceVolume: a.Volume + b.Volume);

            Assert.That(concavity, Is.GreaterThan(0.0));
            Assert.That(double.IsInfinity(concavity) || double.IsNaN(concavity), Is.False);
        }

        [Test]
        public void Reduce_is_a_no_op_when_already_within_the_cap()
        {
            HullForge.ConvexHull box = Box(Vector3.Zero);

            HullForge.ConvexHull reduced = HullTools.Reduce(box, box.Vertices.Length);

            Assert.That(reduced, Is.SameAs(box));
        }

        [Test]
        public void Reduce_caps_vertex_count_and_stays_valid()
        {
            HullForge.ConvexHull sphere = HullForge.ConvexHull.Compute(MeshFixtures.Sphere().Positions.Span);

            HullForge.ConvexHull reduced = HullTools.Reduce(sphere, 8);

            Assert.That(reduced.Vertices.Length, Is.LessThanOrEqualTo(8));
            Assert.That(reduced.TryValidate(out var error), Is.True, error.ToString());
        }
    }
}
