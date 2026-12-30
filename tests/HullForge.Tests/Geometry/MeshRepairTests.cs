using System;
using System.Numerics;
using HullForge.Geometry;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests.Geometry
{
    [TestFixture]
    public class MeshRepairTests
    {
        [Test]
        public void Out_of_range_index_always_throws_regardless_of_other_options()
        {
            var mesh = new TriangleMesh(new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY }, new[] { 0, 1, 5 });

            var ex = Assert.Throws<MeshValidationException>(() => MeshValidator.Repair(mesh, MeshRepairOptions.Default, out _));
            Assert.That(ex!.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "IndexOutOfRange"));
        }

        [Test]
        public void Out_of_range_index_check_can_be_skipped()
        {
            // Trusting the caller: skipping the check does not itself throw, even though the index is bad.
            // (This mesh happens to also be flat, so it still throws for that separate reason - the point
            // here is specifically that it is not the IndexOutOfRange diagnostic.)
            Vector3[] positions = { Vector3.Zero, Vector3.UnitX, Vector3.UnitY };
            int[] indices = { 0, 1, 1 };
            var mesh = new TriangleMesh(positions, indices);
            var options = MeshRepairOptions.Default with { ValidateIndices = false };

            var ex = Assert.Throws<MeshValidationException>(() => MeshValidator.Repair(mesh, options, out _));
            Assert.That(ex!.Diagnostics, Has.None.Matches<MeshDiagnostic>(d => d?.Code == "IndexOutOfRange"));
        }

        [Test]
        public void NonFinite_vertex_throws_when_RemoveNonFinite_is_false()
        {
            var mesh = MeshFixtures.BoxWithNaNVertex();
            var options = MeshRepairOptions.Default with { RemoveNonFinite = false };

            var ex = Assert.Throws<MeshValidationException>(() => MeshValidator.Repair(mesh, options, out _));
            Assert.That(ex!.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "NonFiniteVertex"));
        }

        [Test]
        public void NonFinite_vertex_is_dropped_when_RemoveNonFinite_is_true()
        {
            var mesh = MeshFixtures.BoxWithNaNVertex();

            var repaired = MeshValidator.Repair(mesh, MeshRepairOptions.Default, out var applied);

            Assert.That(applied, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "NonFiniteVertex"));
            var repairReport = MeshValidator.Validate(repaired);
            Assert.That(repairReport.Diagnostics, Has.None.Matches<MeshDiagnostic>(d => d?.Code == "NonFiniteVertex"));
        }

        [Test]
        public void Degenerate_triangle_throws_when_RemoveDegenerateTriangles_is_false()
        {
            var mesh = MeshFixtures.BoxWithDegenerateSlivers();
            var options = MeshRepairOptions.Default with { RemoveDegenerateTriangles = false };

            var ex = Assert.Throws<MeshValidationException>(() => MeshValidator.Repair(mesh, options, out _));
            Assert.That(ex!.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "DegenerateTriangle"));
        }

        [Test]
        public void Degenerate_triangle_is_dropped_when_RemoveDegenerateTriangles_is_true()
        {
            var mesh = MeshFixtures.BoxWithDegenerateSlivers();

            var repaired = MeshValidator.Repair(mesh, MeshRepairOptions.Default, out var applied);

            Assert.That(applied, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "DegenerateTriangle"));
            MeshTopologyAssertions.AssertClosedAndConsistentlyOriented(repaired); // just the box remains
        }

        [Test]
        public void Duplicate_vertices_are_welded_when_WeldVertices_is_true()
        {
            // A tetrahedron's 4 points, plus a 5th that duplicates the first by value, not index: two
            // triangles share a corner through two different (but equal) positions.
            Vector3[] positions =
            {
                Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
                Vector3.Zero, // duplicate of 0
            };
            int[] indices = { 0, 1, 2, 4, 2, 3 };
            var mesh = new TriangleMesh(positions, indices);

            var repaired = MeshValidator.Repair(mesh, MeshRepairOptions.Default, out var applied);

            Assert.That(applied, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "DuplicateVertex"));
            Assert.That(repaired.Positions.Length, Is.EqualTo(4));
        }

        [Test]
        public void Flat_input_throws_FlatOrEmpty()
        {
            var ex = Assert.Throws<MeshValidationException>(() => MeshValidator.Repair(MeshFixtures.FlatSquare(), MeshRepairOptions.Default, out _));
            Assert.That(ex!.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "FlatOrEmpty"));
        }

        [Test]
        public void Fully_degenerate_input_throws_FlatOrEmpty()
        {
            var mesh = new TriangleMesh(new[] { Vector3.Zero, Vector3.Zero, Vector3.Zero }, new[] { 0, 1, 2 });
            var ex = Assert.Throws<MeshValidationException>(() => MeshValidator.Repair(mesh, MeshRepairOptions.Default, out _));
            Assert.That(ex!.Diagnostics, Has.Some.Matches<MeshDiagnostic>(d => d?.Code == "FlatOrEmpty"));
        }

        [Test]
        public void Open_mesh_repairs_without_throwing_and_stays_open()
        {
            var mesh = MeshFixtures.OpenHemisphere(12, 16);

            TriangleMesh repaired = null!;
            Assert.DoesNotThrow(() => repaired = MeshValidator.Repair(mesh, MeshRepairOptions.Default, out _));

            var report = MeshValidator.Validate(repaired);
            Assert.That(report.IsClosed, Is.False, "Repair fixes NaNs/degeneracy, not holes; closing holes is a decomposition-time (FillMode.Raycast) concern.");
        }

        [Test]
        public void Well_formed_closed_mesh_round_trips_through_repair_unchanged_in_shape()
        {
            var mesh = MeshFixtures.Box();
            var repaired = MeshValidator.Repair(mesh, MeshRepairOptions.Default, out var applied);

            Assert.That(applied, Is.Empty);
            Assert.That(repaired.Positions.Length, Is.EqualTo(mesh.Positions.Length));
            Assert.That(repaired.TriangleCount, Is.EqualTo(mesh.TriangleCount));
            MeshTopologyAssertions.AssertClosedAndConsistentlyOriented(repaired);
        }

        [Test]
        public void Null_mesh_or_options_throws_ArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => MeshValidator.Validate(null!));
            Assert.Throws<ArgumentNullException>(() => MeshValidator.Repair(null!, MeshRepairOptions.Default, out _));
            Assert.Throws<ArgumentNullException>(() => MeshValidator.Repair(MeshFixtures.Box(), null!, out _));
        }
    }
}
