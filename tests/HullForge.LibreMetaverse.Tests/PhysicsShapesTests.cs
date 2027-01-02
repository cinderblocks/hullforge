using System;
using System.Collections.Generic;
using System.Numerics;
using HullForge.LibreMetaverse.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.LibreMetaverse.Tests
{
    [TestFixture]
    public class PhysicsShapesTests
    {
        [Test]
        public void ToTriangleMesh_reproduces_the_prims_faces_scaled_by_Scale()
        {
            TriangleMesh mesh = PrimMeshFixtures.Box();
            var scale = new Vector3(2f, 3f, 4f);
            var prim = PrimMeshFixtures.ToModelPrim(mesh, scale);

            TriangleMesh converted = PhysicsShapes.ToTriangleMesh(prim);

            Assert.That(converted.TriangleCount, Is.EqualTo(mesh.TriangleCount));
            for (int i = 0; i < mesh.Positions.Length; i++)
            {
                Vector3 expected = mesh.Positions.Span[i] * scale;
                Assert.That(Vector3.Distance(converted.Positions.Span[i], expected), Is.LessThan(1e-5f));
            }
        }

        [Test]
        public void ToTriangleMesh_treats_a_non_positive_scale_component_as_one()
        {
            TriangleMesh mesh = PrimMeshFixtures.Box();
            var prim = PrimMeshFixtures.ToModelPrim(mesh, new Vector3(0f, -1f, 1f));

            TriangleMesh converted = PhysicsShapes.ToTriangleMesh(prim);

            for (int i = 0; i < mesh.Positions.Length; i++)
            {
                Vector3 expected = mesh.Positions.Span[i];
                Assert.That(Vector3.Distance(converted.Positions.Span[i], expected), Is.LessThan(1e-5f));
            }
        }

        [Test]
        public void BuildBaseHull_of_a_closed_mesh_is_a_valid_hull_that_contains_every_mesh_vertex()
        {
            // Box(), not Sphere(): well under the 256-vertex cap, so BuildBaseHull returns the exact
            // hull with no reduction and containment holds to floating-point tolerance. A capped/reduced
            // hull's containment tolerance is a property of ConvexHull.Compute's own vertex reduction
            // (exercised directly by M3's own tests), not something this adapter-level test re-verifies.
            TriangleMesh mesh = PrimMeshFixtures.Box();

            IReadOnlyList<Vector3> baseHull = PhysicsShapes.BuildBaseHull(mesh);

            Assert.That(baseHull.Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(baseHull.Count, Is.LessThanOrEqualTo(MeshPhysicsLimits.MaxVerticesPerHull));

            var hullArray = new Vector3[baseHull.Count];
            for (int i = 0; i < hullArray.Length; i++)
            {
                hullArray[i] = baseHull[i];
            }

            ConvexHull hull = ConvexHull.Compute(hullArray);
            Assert.That(hull.TryValidate(out _), Is.True);

            float tolerance = (float)Math.Max(1e-4, hull.Bounds.Size.Length() * 1e-4);
            foreach (Vector3 meshVertex in mesh.Positions.Span)
            {
                Assert.That(IsInsideOrOnHull(hull, meshVertex, tolerance), Is.True,
                    $"Mesh vertex {meshVertex} is outside the base hull.");
            }
        }

        private static bool IsInsideOrOnHull(ConvexHull hull, Vector3 point, float tolerance)
        {
            ReadOnlySpan<Vector3> vertices = hull.Vertices.Span;
            ReadOnlySpan<int> indices = hull.Indices.Span;
            for (int t = 0; t < indices.Length; t += 3)
            {
                Vector3 a = vertices[indices[t]];
                Vector3 b = vertices[indices[t + 1]];
                Vector3 c = vertices[indices[t + 2]];
                Vector3 normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                if (Vector3.Dot(normal, point - a) > tolerance)
                {
                    return false;
                }
            }

            return true;
        }

        [Test]
        public void BuildBaseHull_of_a_flat_mesh_falls_back_to_the_bounding_box()
        {
            Vector3[] positions = { new(-1, -1, 0), new(1, -1, 0), new(1, 1, 0), new(-1, 1, 0) };
            int[] indices = { 0, 1, 2, 0, 2, 3 };
            var mesh = new TriangleMesh(positions, indices);

            IReadOnlyList<Vector3> baseHull = PhysicsShapes.BuildBaseHull(mesh);

            Assert.That(baseHull.Count, Is.EqualTo(8));
            foreach (Vector3 p in baseHull)
            {
                Assert.That(p.Z, Is.EqualTo(0f));
            }
        }

        [Test]
        public void Analyze_produces_a_valid_decomposition()
        {
            TriangleMesh mesh = PrimMeshFixtures.Torus();

            PhysicsDecomposition decomposition = PhysicsShapes.Analyze(mesh, AnalyzeOptions.Default);

            Assert.DoesNotThrow(decomposition.Validate);
            Assert.That(decomposition.Hulls.Count, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void Simplify_with_RetainPercent_1_leaves_the_hull_count_unchanged()
        {
            TriangleMesh mesh = PrimMeshFixtures.Torus();
            PhysicsDecomposition analyzed = PhysicsShapes.Analyze(mesh, AnalyzeOptions.Default);

            PhysicsDecomposition simplified = PhysicsShapes.Simplify(analyzed, new SimplifyOptions { RetainPercent = 1.0 });

            Assert.That(simplified.Hulls.Count, Is.EqualTo(analyzed.Hulls.Count));
        }

        [Test]
        public void Simplify_with_RetainPercent_0_collapses_to_one_hull()
        {
            TriangleMesh mesh = PrimMeshFixtures.Torus();
            PhysicsDecomposition analyzed = PhysicsShapes.Analyze(mesh, AnalyzeOptions.Default with { MaxHulls = 16 });
            Assert.That(analyzed.Hulls.Count, Is.GreaterThan(1));

            PhysicsDecomposition simplified = PhysicsShapes.Simplify(analyzed, new SimplifyOptions { RetainPercent = 0.0 });

            Assert.That(simplified.Hulls.Count, Is.EqualTo(1));
        }

        [Test]
        public void Simplify_with_DetailScale_merges_once_the_threshold_exceeds_the_hulls_concavity()
        {
            // Pins the chosen semantics concretely (DetailScale is passed straight through as
            // HullTools.MergeByConcavity's already-normalized maxConcavity - see PhysicsShapes.Simplify's
            // own doc comment for why this diverges from DESIGN.md section 4.3's literal pseudocode):
            // on this fixture, 0.01 is below every pair's concavity (no merge) and 0.05 is above all of
            // them (full merge to one hull). Values measured directly against this implementation, not
            // derived from a formula - a regression that changes the merge threshold's units (e.g.
            // multiplying by a reference volume again) would move these numbers enough to fail.
            TriangleMesh mesh = PrimMeshFixtures.Torus();
            PhysicsDecomposition analyzed = PhysicsShapes.Analyze(mesh, AnalyzeOptions.Default with { MaxHulls = 16 });
            Assert.That(analyzed.Hulls.Count, Is.EqualTo(16));

            PhysicsDecomposition belowThreshold = PhysicsShapes.Simplify(
                analyzed, new SimplifyOptions { Method = SimplifyMethod.DetailScale, DetailScale = 0.01 });
            Assert.That(belowThreshold.Hulls.Count, Is.EqualTo(16));

            PhysicsDecomposition aboveThreshold = PhysicsShapes.Simplify(
                analyzed, new SimplifyOptions { Method = SimplifyMethod.DetailScale, DetailScale = 0.05 });
            Assert.That(aboveThreshold.Hulls.Count, Is.EqualTo(1));
        }
    }
}
