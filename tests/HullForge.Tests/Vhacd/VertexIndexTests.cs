using System;
using System.Collections.Generic;
using HullForge.Geometry;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Vhacd
{
    [TestFixture]
    public class VertexIndexTests
    {
        [Test]
        public void Distinct_far_apart_points_get_distinct_indices()
        {
            var index = new VertexIndex(granularity: 0.01, snapToGrid: false);

            int a = index.GetIndex(new Vec3d(0, 0, 0), out bool aNew);
            int b = index.GetIndex(new Vec3d(5, 5, 5), out bool bNew);

            Assert.That(aNew, Is.True);
            Assert.That(bNew, Is.True);
            Assert.That(a, Is.Not.EqualTo(b));
            Assert.That(index.VertexCount, Is.EqualTo(2));
        }

        [Test]
        public void A_point_within_one_granularity_of_an_existing_one_reuses_its_index()
        {
            var index = new VertexIndex(granularity: 0.1, snapToGrid: false);

            int a = index.GetIndex(new Vec3d(1.0, 1.0, 1.0), out _);
            int b = index.GetIndex(new Vec3d(1.02, 1.0, 1.0), out bool bNew);

            Assert.That(bNew, Is.False);
            Assert.That(b, Is.EqualTo(a));
            Assert.That(index.VertexCount, Is.EqualTo(1));
        }

        [Test]
        public void A_point_beyond_one_granularity_away_gets_its_own_index()
        {
            var index = new VertexIndex(granularity: 0.1, snapToGrid: false);

            int a = index.GetIndex(new Vec3d(0, 0, 0), out _);
            int b = index.GetIndex(new Vec3d(1.0, 0, 0), out bool bNew);

            Assert.That(bNew, Is.True);
            Assert.That(b, Is.Not.EqualTo(a));
        }

        [TestCase(2.7, -1.3, 0.9, 2.0, -1.0, 0.0)]
        [TestCase(0.0, -0.1, 3.999, 0.0, 0.0, 3.0)]
        public void SnapToGrid_truncates_each_axis_to_its_own_grid_cell(
            double x, double y, double z, double expectedX, double expectedY, double expectedZ)
        {
            var index = new VertexIndex(granularity: 1.0, snapToGrid: true);

            Vec3d snapped = index.SnapToGrid(new Vec3d(x, y, z));

            Assert.That(snapped.X, Is.EqualTo(expectedX).Within(1e-9));
            Assert.That(snapped.Y, Is.EqualTo(expectedY).Within(1e-9));
            Assert.That(snapped.Z, Is.EqualTo(expectedZ).Within(1e-9));
        }

        [Test]
        public void Many_well_separated_random_points_each_weld_to_a_consistent_index_regardless_of_query_order()
        {
            var random = new Random(12345);
            var points = new Vec3d[500];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new Vec3d(random.NextDouble() * 10, random.NextDouble() * 10, random.NextDouble() * 10);
            }

            // Granularity far smaller than the random spread: every point should end up as its own vertex.
            var index = new VertexIndex(granularity: 1e-6, snapToGrid: false);
            var indices = new int[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                indices[i] = index.GetIndex(points[i], out bool isNew);
                Assert.That(isNew, Is.True, $"point {i} should not collide with an earlier one");
            }

            Assert.That(new HashSet<int>(indices).Count, Is.EqualTo(points.Length));
            Assert.That(index.VertexCount, Is.EqualTo(points.Length));

            for (int i = points.Length - 1; i >= 0; i--)
            {
                int again = index.GetIndex(points[i], out bool isNew);
                Assert.That(isNew, Is.False, $"point {i} must already be indexed");
                Assert.That(again, Is.EqualTo(indices[i]));
            }

            Assert.That(index.VertexCount, Is.EqualTo(points.Length), "re-querying existing points must not add vertices");
        }

        [Test]
        public void Vertices_are_returned_in_insertion_order()
        {
            var index = new VertexIndex(granularity: 0.01, snapToGrid: false);
            var p0 = new Vec3d(1, 2, 3);
            var p1 = new Vec3d(4, 5, 6);

            index.GetIndex(p0, out _);
            index.GetIndex(p1, out _);

            Assert.That(index.Vertices[0].X, Is.EqualTo(1.0));
            Assert.That(index.Vertices[1].X, Is.EqualTo(4.0));
        }
    }
}
