using System.Numerics;
using HullForge.Geometry;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests.Geometry
{
    [TestFixture]
    public class PointCloudAnalysisTests
    {
        [Test]
        public void Thin_plate_with_genuine_thickness_is_rank_3()
        {
            // 5x5x0.01: thin, but not flat. The eigenvalue along the short axis is tiny relative to the
            // other two, which is exactly the case the closed-form solver has to get right - too eager a
            // "near enough to zero" threshold would misreport this as a plane.
            var mesh = MeshFixtures.ThinPlate();

            int rank = PointCloudAnalysis.Rank(mesh.Positions.Span);

            Assert.That(rank, Is.EqualTo(3));
        }

        [Test]
        public void Flat_square_off_axis_is_still_rank_2()
        {
            // Same points as MeshFixtures.FlatSquare, rotated off every coordinate axis so the plane they
            // span isn't aligned with the covariance matrix's axes. An axis-aligned flat mesh can pass by
            // having a zero column; this is the case the eigen-decomposition exists to handle.
            var square = MeshFixtures.FlatSquare();
            var sourcePositions = square.Positions.Span;
            var rotation = Matrix4x4.CreateFromYawPitchRoll(0.4f, 0.7f, 1.1f);
            var rotated = new Vector3[sourcePositions.Length];
            for (int i = 0; i < rotated.Length; i++)
            {
                rotated[i] = Vector3.Transform(sourcePositions[i], rotation);
            }

            int rank = PointCloudAnalysis.Rank(rotated);

            Assert.That(rank, Is.EqualTo(2));
        }

        [Test]
        public void Single_point_is_rank_0_and_two_points_are_rank_1()
        {
            Assert.That(PointCloudAnalysis.Rank(new[] { new Vector3(3, -2, 7) }), Is.EqualTo(0));
            Assert.That(PointCloudAnalysis.Rank(new[] { Vector3.Zero, new Vector3(2, 2, 2) }), Is.EqualTo(1));
        }
    }
}
