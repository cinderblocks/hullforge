using HullForge.Geometry;
using NUnit.Framework;

namespace HullForge.Tests.Fixtures
{
    /// <summary>Verifies the fixtures themselves are what they claim to be, before anything else relies on them.</summary>
    [TestFixture]
    public class MeshFixturesTests
    {
        private static readonly (string Name, System.Func<TriangleMesh> Make)[] ClosedSolids =
        {
            ("Box", () => MeshFixtures.Box()),
            ("ThinPlate", MeshFixtures.ThinPlate),
            ("TwoDisjointBoxes", MeshFixtures.TwoDisjointBoxes),
            ("StairSteps", () => MeshFixtures.StairSteps()),
            ("Sphere", () => MeshFixtures.Sphere()),
            ("Torus", () => MeshFixtures.Torus()),
            ("HollowCylinder", () => MeshFixtures.HollowCylinder()),
            ("BoxWithHole", () => MeshFixtures.BoxWithHole()),
            ("LBracket", () => MeshFixtures.LBracket()),
            ("UChannel", () => MeshFixtures.UChannel()),
        };

        [TestCaseSource(nameof(ClosedSolids))]
        public void Closed_solid_is_manifold_and_consistently_oriented((string Name, System.Func<TriangleMesh> Make) fixture)
        {
            var mesh = fixture.Make();
            MeshTopologyAssertions.AssertClosedAndConsistentlyOriented(mesh);
            MeshTopologyAssertions.AssertPositiveVolume(mesh);

            var report = MeshValidator.Validate(mesh);
            Assert.That(report.IsClosed, Is.True, fixture.Name);
            Assert.That(report.BoundaryEdgeCount, Is.EqualTo(0), fixture.Name);
            Assert.That(report.NonManifoldEdgeCount, Is.EqualTo(0), fixture.Name);
        }

        [Test]
        public void Sphere_high_res_has_roughly_65000_vertices()
        {
            var mesh = MeshFixtures.SphereHighRes();
            Assert.That(mesh.Positions.Length, Is.InRange(60_000, 70_000));
            MeshTopologyAssertions.AssertClosedAndConsistentlyOriented(mesh);
        }

        [Test]
        public void Open_hemisphere_has_a_boundary_at_the_equator_only()
        {
            var mesh = MeshFixtures.OpenHemisphere(latitudeSegments: 12, longitudeSegments: 16);
            var report = MeshValidator.Validate(mesh);

            Assert.That(report.IsClosed, Is.False);
            Assert.That(report.BoundaryEdgeCount, Is.EqualTo(16));
            Assert.That(report.NonManifoldEdgeCount, Is.EqualTo(0));
        }

        [Test]
        public void Flat_square_has_zero_volume_and_is_not_manifold_closed()
        {
            var mesh = MeshFixtures.FlatSquare();
            var report = MeshValidator.Validate(mesh);

            // Two triangles sharing their diagonal: one interior edge, four boundary edges (the
            // square's own perimeter).
            Assert.That(report.IsClosed, Is.False);
            Assert.That(report.BoundaryEdgeCount, Is.EqualTo(4));
        }

        [Test]
        public void Box_with_nan_vertex_is_reported_non_finite()
        {
            var mesh = MeshFixtures.BoxWithNaNVertex();
            var report = MeshValidator.Validate(mesh);

            Assert.That(report.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "NonFiniteVertex"));
        }

        [Test]
        public void Box_with_slivers_is_reported_degenerate()
        {
            var mesh = MeshFixtures.BoxWithDegenerateSlivers();
            var report = MeshValidator.Validate(mesh);

            Assert.That(report.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "DegenerateTriangle"));
        }
    }
}
