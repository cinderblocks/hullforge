using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;

namespace HullForge.LibreMetaverse.Tests
{
    [TestFixture]
    public class PhysicsDecompositionTests
    {
        private static List<Vector3> FourPoints() => new()
        {
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ,
        };

        [Test]
        public void Four_point_base_hull_and_no_decomposition_passes_validation()
        {
            var decomposition = new PhysicsDecomposition(FourPoints(), new List<IReadOnlyList<Vector3>>());
            Assert.DoesNotThrow(decomposition.Validate);
        }

        [Test]
        public void Base_hull_with_too_few_points_throws()
        {
            var decomposition = new PhysicsDecomposition(
                new List<Vector3> { Vector3.Zero, Vector3.UnitX, Vector3.UnitY },
                new List<IReadOnlyList<Vector3>>());

            Assert.Throws<InvalidOperationException>(decomposition.Validate);
        }

        [Test]
        public void More_than_256_hulls_throws()
        {
            var hulls = new List<IReadOnlyList<Vector3>>();
            for (int i = 0; i < MeshPhysicsLimits.MaxHulls + 1; i++)
            {
                hulls.Add(FourPoints());
            }

            var decomposition = new PhysicsDecomposition(FourPoints(), hulls);

            Assert.Throws<InvalidOperationException>(decomposition.Validate);
        }

        [Test]
        public void Hull_with_too_few_points_throws()
        {
            var hulls = new List<IReadOnlyList<Vector3>>
            {
                new List<Vector3> { Vector3.Zero, Vector3.UnitX, Vector3.UnitY },
            };

            var decomposition = new PhysicsDecomposition(FourPoints(), hulls);

            Assert.Throws<InvalidOperationException>(decomposition.Validate);
        }

        [Test]
        public void Hull_with_257_points_throws()
        {
            var points = new List<Vector3>();
            for (int i = 0; i < MeshPhysicsLimits.MaxVerticesPerHull + 1; i++)
            {
                points.Add(new Vector3(i, 0, 0));
            }

            var hulls = new List<IReadOnlyList<Vector3>> { points };
            var decomposition = new PhysicsDecomposition(FourPoints(), hulls);

            Assert.Throws<InvalidOperationException>(decomposition.Validate);
        }
    }
}
