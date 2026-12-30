using System;
using System.Numerics;
using NUnit.Framework;

namespace HullForge.Tests
{
    [TestFixture]
    public class TriangleMeshTests
    {
        [Test]
        public void FromInterleaved_builds_expected_positions_and_triangle_count()
        {
            float[] xyz = { 0, 0, 0, 1, 0, 0, 0, 1, 0 };
            int[] indices = { 0, 1, 2 };

            var mesh = TriangleMesh.FromInterleaved(xyz, indices);

            Assert.That(mesh.TriangleCount, Is.EqualTo(1));
            Assert.That(mesh.Positions.Span[1], Is.EqualTo(new Vector3(1, 0, 0)));
            Assert.That(mesh.Indices.Span.ToArray(), Is.EqualTo(indices));
        }

        [Test]
        public void Bounds_covers_every_position()
        {
            float[] xyz = { -1, -2, -3, 4, 5, 6, 0, 0, 0 };
            int[] indices = { 0, 1, 2 };

            var mesh = TriangleMesh.FromInterleaved(xyz, indices);

            Assert.That(mesh.Bounds.Min, Is.EqualTo(new Vector3(-1, -2, -3)));
            Assert.That(mesh.Bounds.Max, Is.EqualTo(new Vector3(4, 5, 6)));
        }

        [Test]
        public void Index_count_not_a_multiple_of_three_throws()
        {
            Vector3[] positions = { Vector3.Zero, Vector3.UnitX, Vector3.UnitY };
            int[] indices = { 0, 1 };

            Assert.Throws<ArgumentException>(() => new TriangleMesh(positions, indices));
        }
    }
}
