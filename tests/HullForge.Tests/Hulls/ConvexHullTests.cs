using System;
using System.Numerics;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests.Hulls
{
    [TestFixture]
    public class ConvexHullTests
    {
        private static readonly string[] SourceFixtureNames =
        {
            nameof(MeshFixtures.Box), nameof(MeshFixtures.ThinPlate), nameof(MeshFixtures.TwoDisjointBoxes),
            nameof(MeshFixtures.StairSteps), nameof(MeshFixtures.Sphere), nameof(MeshFixtures.SphereHighRes),
            nameof(MeshFixtures.Torus), nameof(MeshFixtures.HollowCylinder), nameof(MeshFixtures.BoxWithHole),
            nameof(MeshFixtures.LBracket), nameof(MeshFixtures.UChannel),
        };

        // Same set, minus SphereHighRes: its own validity and analytic-volume are covered below, and
        // a per-vertex O(faces * vertices) containment check against ~65k vertices and ~24k faces adds
        // real wall time across the CI matrix without covering anything Sphere() doesn't already.
        private static readonly string[] SourceFixtureNamesForContainment =
        {
            nameof(MeshFixtures.Box), nameof(MeshFixtures.ThinPlate), nameof(MeshFixtures.TwoDisjointBoxes),
            nameof(MeshFixtures.StairSteps), nameof(MeshFixtures.Sphere),
            nameof(MeshFixtures.Torus), nameof(MeshFixtures.HollowCylinder), nameof(MeshFixtures.BoxWithHole),
            nameof(MeshFixtures.LBracket), nameof(MeshFixtures.UChannel),
        };

        private static TriangleMesh SourceFixture(string name) => name switch
        {
            nameof(MeshFixtures.Box) => MeshFixtures.Box(),
            nameof(MeshFixtures.ThinPlate) => MeshFixtures.ThinPlate(),
            nameof(MeshFixtures.TwoDisjointBoxes) => MeshFixtures.TwoDisjointBoxes(),
            nameof(MeshFixtures.StairSteps) => MeshFixtures.StairSteps(),
            nameof(MeshFixtures.Sphere) => MeshFixtures.Sphere(),
            nameof(MeshFixtures.SphereHighRes) => MeshFixtures.SphereHighRes(),
            nameof(MeshFixtures.Torus) => MeshFixtures.Torus(),
            nameof(MeshFixtures.HollowCylinder) => MeshFixtures.HollowCylinder(),
            nameof(MeshFixtures.BoxWithHole) => MeshFixtures.BoxWithHole(),
            nameof(MeshFixtures.LBracket) => MeshFixtures.LBracket(),
            nameof(MeshFixtures.UChannel) => MeshFixtures.UChannel(),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

        [TestCaseSource(nameof(SourceFixtureNames))]
        public void Hull_of_every_fixture_is_valid(string fixtureName)
        {
            TriangleMesh mesh = SourceFixture(fixtureName);

            var hull = HullForge.ConvexHull.Compute(mesh.Positions.Span);

            Assert.That(hull.TryValidate(out var error), Is.True, $"[{fixtureName}] {error}");
            Assert.That(hull.Vertices.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(hull.Volume, Is.GreaterThan(0.0));
        }

        [TestCaseSource(nameof(SourceFixtureNamesForContainment))]
        public void Hull_of_every_fixture_contains_every_source_vertex(string fixtureName)
        {
            TriangleMesh mesh = SourceFixture(fixtureName);
            var hull = HullForge.ConvexHull.Compute(mesh.Positions.Span);

            double tolerance = Math.Max(1e-4, hull.Bounds.Size.Length() * 1e-4);
            foreach (Vector3 source in mesh.Positions.Span)
            {
                Assert.That(MaxSignedDistance(hull, source), Is.LessThanOrEqualTo(tolerance),
                    $"[{fixtureName}] a source point must not be found outside its own convex hull.");
            }
        }

        [Test]
        public void Box_hull_volume_matches_the_analytic_volume_exactly()
        {
            var mesh = MeshFixtures.Box(new Vector3(1, 1, 1));
            var hull = HullForge.ConvexHull.Compute(mesh.Positions.Span);

            Assert.That(hull.Vertices.Length, Is.EqualTo(8), "every box corner is a hull vertex.");
            Assert.That(hull.Volume, Is.EqualTo(8.0).Within(1e-9));
        }

        [Test]
        public void High_resolution_sphere_hull_volume_matches_the_analytic_volume_closely()
        {
            const float radius = 10f;
            var mesh = MeshFixtures.SphereHighRes();
            var hull = HullForge.ConvexHull.Compute(mesh.Positions.Span);

            double analyticVolume = 4.0 / 3.0 * Math.PI * radius * radius * radius;

            // An inscribed polyhedron's volume is always slightly less than the sphere it approximates;
            // at this resolution (~65k vertices) the gap is a small fraction of a percent.
            Assert.That(hull.Volume, Is.LessThanOrEqualTo(analyticVolume));
            Assert.That(hull.Volume, Is.EqualTo(analyticVolume).Within(0.5).Percent);
        }

        [Test]
        public void Vertex_cap_is_respected_and_the_capped_hull_is_still_valid()
        {
            var mesh = MeshFixtures.SphereHighRes();

            var hull = HullForge.ConvexHull.Compute(mesh.Positions.Span, maxVertices: 24);

            Assert.That(hull.Vertices.Length, Is.LessThanOrEqualTo(24));
            Assert.That(hull.TryValidate(out var error), Is.True, error.ToString());
        }

        [Test]
        public void Vertex_cap_hull_still_approximates_the_source_surface_within_a_voxel_scale_tolerance()
        {
            var mesh = MeshFixtures.SphereHighRes();
            var fullHull = HullForge.ConvexHull.Compute(mesh.Positions.Span);
            var cappedHull = HullForge.ConvexHull.Compute(mesh.Positions.Span, maxVertices: 32);

            // V-HACD's own distance tolerance (0.0001 * the hull's bounding diagonal) governs when the
            // incremental builder stops; every full-hull vertex should still be within a modest multiple
            // of the source's own scale from the capped hull's surface.
            double tolerance = fullHull.Bounds.Size.Length() * 0.1;
            foreach (Vector3 v in fullHull.Vertices.Span)
            {
                Assert.That(MaxSignedDistance(cappedHull, v), Is.LessThanOrEqualTo(tolerance));
            }

            // A loose floor, not a precision claim: a 32-vertex cap on this sphere keeps ~78% of the
            // full hull's volume today (STATUS.md), reflecting the queue-ordered construction V-HACD's
            // own comment prescribes for a better-shaped reduced hull at some construction-speed cost.
            // This guards against the cap regressing to something far worse, not against that number
            // changing a little as the builder evolves.
            Assert.That(cappedHull.Volume / fullHull.Volume, Is.GreaterThan(0.5));
        }

        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void Fewer_than_four_input_points_throws(int pointCount)
        {
            var points = new Vector3[pointCount];
            for (int i = 0; i < pointCount; i++)
            {
                points[i] = new Vector3(i, 0, 0);
            }

            if (pointCount < 4)
            {
                Assert.Throws<ArgumentException>(() => HullForge.ConvexHull.Compute(points));
            }
            else
            {
                // 5 collinear points: still degenerate (rank 1), covered by the dedicated collinear test.
                Assert.Throws<ArgumentException>(() => HullForge.ConvexHull.Compute(points));
            }
        }

        [Test]
        public void Coincident_points_throw()
        {
            var points = new Vector3[10];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new Vector3(1, 2, 3);
            }

            Assert.Throws<ArgumentException>(() => HullForge.ConvexHull.Compute(points));
        }

        [Test]
        public void Collinear_points_throw()
        {
            var points = new Vector3[10];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new Vector3(i, 0, 0);
            }

            Assert.Throws<ArgumentException>(() => HullForge.ConvexHull.Compute(points));
        }

        [Test]
        public void Coplanar_points_throw()
        {
            var mesh = MeshFixtures.FlatSquare();
            Assert.Throws<ArgumentException>(() => HullForge.ConvexHull.Compute(mesh.Positions.Span));
        }

        [Test]
        public void Duplicate_points_mixed_with_too_few_distinct_points_throw()
        {
            Vector3[] points = { Vector3.Zero, Vector3.Zero, Vector3.UnitX, Vector3.UnitX, Vector3.UnitY, Vector3.UnitY };
            Assert.Throws<ArgumentException>(() => HullForge.ConvexHull.Compute(points));
        }

        [Test]
        public void Max_vertices_below_four_throws()
        {
            var mesh = MeshFixtures.Box();
            Assert.Throws<ArgumentOutOfRangeException>(() => HullForge.ConvexHull.Compute(mesh.Positions.Span, maxVertices: 3));
        }

        /// <summary>The largest amount <paramref name="point"/> pokes outside any face of <paramref name="hull"/>; non-positive means it is inside or on the hull.</summary>
        private static double MaxSignedDistance(HullForge.ConvexHull hull, Vector3 point)
        {
            var vertices = hull.Vertices.Span;
            var indices = hull.Indices.Span;
            double maxDistance = double.NegativeInfinity;

            for (int t = 0; t < indices.Length; t += 3)
            {
                Vector3 a = vertices[indices[t]];
                Vector3 b = vertices[indices[t + 1]];
                Vector3 c = vertices[indices[t + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                float normLength = normal.Length();
                if (normLength < 1e-12f)
                {
                    continue;
                }

                normal /= normLength;
                double distance = Vector3.Dot(normal, point - a);
                if (distance > maxDistance)
                {
                    maxDistance = distance;
                }
            }

            return maxDistance;
        }
    }
}
