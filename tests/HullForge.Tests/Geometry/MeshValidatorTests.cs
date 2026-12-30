using System.Numerics;
using HullForge.Geometry;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests.Geometry
{
    [TestFixture]
    public class MeshValidatorTests
    {
        [Test]
        public void Validate_never_throws_on_an_out_of_range_index()
        {
            var mesh = new TriangleMesh(new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY }, new[] { 0, 1, 5 });

            MeshValidationReport? report = null;
            Assert.DoesNotThrow(() => report = MeshValidator.Validate(mesh));
            Assert.That(report!.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "IndexOutOfRange"));
        }

        [Test]
        public void Validate_never_throws_on_a_fully_degenerate_mesh()
        {
            var mesh = new TriangleMesh(new[] { Vector3.Zero, Vector3.Zero, Vector3.Zero }, new[] { 0, 1, 2 });
            Assert.DoesNotThrow(() => MeshValidator.Validate(mesh));
        }

        [Test]
        public void Closed_box_reports_no_boundary_and_no_non_manifold_edges()
        {
            var report = MeshValidator.Validate(MeshFixtures.Box());
            Assert.That(report.IsClosed, Is.True);
            Assert.That(report.Diagnostics, Has.None.Matches<MeshDiagnostic>(d => d?.Code == "OpenMesh"));
            Assert.That(report.Diagnostics, Has.None.Matches<MeshDiagnostic>(d => d?.Code == "NonManifoldEdge"));
        }

        [Test]
        public void Open_hemisphere_reports_an_open_mesh_diagnostic_and_boundary_count()
        {
            var mesh = MeshFixtures.OpenHemisphere(12, 16);
            var report = MeshValidator.Validate(mesh);

            Assert.That(report.IsClosed, Is.False);
            Assert.That(report.BoundaryEdgeCount, Is.GreaterThan(0));
            Assert.That(report.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "OpenMesh"));
        }

        [Test]
        public void Non_manifold_edge_is_detected_when_three_triangles_share_one_edge()
        {
            // A shared edge (0,1) used by three triangles fanning out to 2, 3 and 4.
            Vector3[] positions =
            {
                Vector3.Zero, Vector3.UnitX,
                new(0, 1, 0), new(0, 0, 1), new(0, -1, 0.5f),
            };
            int[] indices = { 0, 1, 2, 0, 1, 3, 0, 1, 4 };
            var mesh = new TriangleMesh(positions, indices);

            var report = MeshValidator.Validate(mesh);
            Assert.That(report.NonManifoldEdgeCount, Is.EqualTo(1));
            Assert.That(report.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "NonManifoldEdge"));
        }

        [Test]
        public void Duplicate_vertices_are_reported()
        {
            Vector3[] positions = { Vector3.Zero, Vector3.Zero, Vector3.UnitX, Vector3.UnitY };
            int[] indices = { 0, 2, 3 };
            var report = MeshValidator.Validate(new TriangleMesh(positions, indices));

            Assert.That(report.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "DuplicateVertex"));
        }
    }
}
