using System;
using System.Numerics;
using HullForge.Geometry;
using HullForge.Tests.Fixtures;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Vhacd
{
    [TestFixture]
    public class AabbTreeTests
    {
        private static Vec3d[] ToVec3d(ReadOnlySpan<Vector3> positions)
        {
            var result = new Vec3d[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                result[i] = Vec3d.FromSingle(positions[i]);
            }

            return result;
        }

        private static AabbTree BuildTree(TriangleMesh mesh) => new(ToVec3d(mesh.Positions.Span), mesh.Indices.Span);

        [Test]
        public void Extents_match_the_mesh_bounds()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(2, 3, 4));
            AabbTree tree = BuildTree(box);

            Vec3d min = tree.GetMinExtents();
            Vec3d max = tree.GetMaxExtents();

            Assert.That(min.X, Is.EqualTo(-2.0).Within(1e-9));
            Assert.That(min.Y, Is.EqualTo(-3.0).Within(1e-9));
            Assert.That(min.Z, Is.EqualTo(-4.0).Within(1e-9));
            Assert.That(max.X, Is.EqualTo(2.0).Within(1e-9));
            Assert.That(max.Y, Is.EqualTo(3.0).Within(1e-9));
            Assert.That(max.Z, Is.EqualTo(4.0).Within(1e-9));
        }

        [Test]
        public void TraceRay_from_outside_hits_the_near_face_with_valid_barycentrics()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            AabbTree tree = BuildTree(box);

            bool hit = tree.TraceRay(new Vec3d(0, 0, 5), new Vec3d(0, 0, -1),
                out double t, out double u, out double v, out double w, out _, out int faceIndex);

            Assert.That(hit, Is.True);
            Assert.That(t, Is.EqualTo(4.0).Within(1e-9));
            Assert.That(faceIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(u + v + w, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void TraceRay_segment_overload_rejects_a_hit_beyond_the_segment()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            AabbTree tree = BuildTree(box);

            // The box's near face is at z = 1; a segment that stops at z = 2 never reaches it.
            bool hit = tree.TraceRay(new Vec3d(0, 0, 5), new Vec3d(0, 0, 2), out _, out _, out _);

            Assert.That(hit, Is.False);
        }

        [Test]
        public void TraceRay_segment_overload_hits_when_the_segment_reaches_the_surface()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            AabbTree tree = BuildTree(box);

            bool hit = tree.TraceRay(new Vec3d(0, 0, 5), new Vec3d(0, 0, -5), out _, out _, out Vec3d hitLocation);

            Assert.That(hit, Is.True);
            Assert.That(hitLocation.Z, Is.EqualTo(1.0).Within(1e-9));
        }

        [Test]
        public void Counting_overload_votes_outside_for_a_ray_fired_from_outside_the_box()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            AabbTree tree = BuildTree(box);

            uint inside = 0, outside = 0;
            bool hit = tree.TraceRay(new Vec3d(0, 0, 5), new Vec3d(0, 0, -1), ref inside, ref outside);

            Assert.That(hit, Is.True);
            Assert.That(outside, Is.EqualTo(1u));
            Assert.That(inside, Is.EqualTo(0u));
        }

        [Test]
        public void Counting_overload_votes_inside_for_a_ray_fired_from_the_boxs_center()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            AabbTree tree = BuildTree(box);

            uint inside = 0, outside = 0;
            bool hit = tree.TraceRay(new Vec3d(0, 0, 0), new Vec3d(0, 0, 1), ref inside, ref outside);

            Assert.That(hit, Is.True);
            Assert.That(inside, Is.EqualTo(1u));
            Assert.That(outside, Is.EqualTo(0u));
        }

        [Test]
        public void GetClosestPointWithinDistance_finds_the_nearest_surface_point()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            AabbTree tree = BuildTree(box);

            bool found = tree.GetClosestPointWithinDistance(new Vec3d(0, 0, 5), 10.0, out Vec3d closest);

            Assert.That(found, Is.True);
            Assert.That(closest.Z, Is.EqualTo(1.0).Within(1e-9));
            Assert.That(Math.Abs(closest.X), Is.LessThanOrEqualTo(1.0 + 1e-9));
            Assert.That(Math.Abs(closest.Y), Is.LessThanOrEqualTo(1.0 + 1e-9));
        }

        [Test]
        public void GetClosestPointWithinDistance_fails_beyond_the_distance_limit()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            AabbTree tree = BuildTree(box);

            bool found = tree.GetClosestPointWithinDistance(new Vec3d(0, 0, 5), 1.0, out _);

            Assert.That(found, Is.False);
        }

        [Test]
        public void Constructor_rejects_an_index_count_not_a_multiple_of_three()
        {
            var vertices = new[] { new Vec3d(0, 0, 0), new Vec3d(1, 0, 0), new Vec3d(0, 1, 0) };
            Assert.Throws<ArgumentException>(() => new AabbTree(vertices, new[] { 0, 1 }));
        }

        [Test]
        public void Constructor_rejects_zero_triangles()
        {
            var vertices = new[] { new Vec3d(0, 0, 0) };
            Assert.Throws<ArgumentException>(() => new AabbTree(vertices, Array.Empty<int>()));
        }

        [TestCase(nameof(MeshFixtures.SphereHighRes))]
        [TestCase(nameof(MeshFixtures.Torus))]
        [TestCase(nameof(MeshFixtures.HollowCylinder))]
        public void Build_succeeds_on_every_larger_fixture(string fixtureName)
        {
            TriangleMesh mesh = fixtureName switch
            {
                nameof(MeshFixtures.SphereHighRes) => MeshFixtures.SphereHighRes(),
                nameof(MeshFixtures.Torus) => MeshFixtures.Torus(),
                nameof(MeshFixtures.HollowCylinder) => MeshFixtures.HollowCylinder(),
                _ => throw new ArgumentOutOfRangeException(nameof(fixtureName)),
            };

            Assert.DoesNotThrow(() => BuildTree(mesh));
        }
    }
}
