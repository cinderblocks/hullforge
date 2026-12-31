using System;
using System.Linq;
using System.Numerics;
using CsCheck;
using NUnit.Framework;

namespace HullForge.Tests.Hulls
{
    /// <summary>Random point clouds, not just hand-built fixtures, must still produce a valid hull or a documented exception - never anything else, and never a different answer on a second run.</summary>
    [TestFixture]
    public class ConvexHullPropertyTests
    {
        private static readonly Gen<Vector3[]> RandomPointClouds =
            Gen.Int[20, 200].SelectMany(count =>
                Gen.Double[-100.0, 100.0].Array[count, count].Select(coords =>
                    Enumerable.Range(0, count)
                        .Select(i => new Vector3((float)coords[i], (float)coords[(i + 1) % count], (float)coords[(i + 2) % count]))
                        .ToArray()));

        [Test]
        public void Random_point_clouds_produce_a_valid_hull_or_a_documented_degenerate_exception()
        {
            RandomPointClouds.Sample(points =>
            {
                HullForge.ConvexHull? hull = null;
                try
                {
                    hull = HullForge.ConvexHull.Compute(points);
                }
                catch (ArgumentException)
                {
                    // A degenerate (coincident/collinear/coplanar) cloud is a documented outcome.
                    return;
                }

                Assert.That(hull!.TryValidate(out var error), Is.True, error.ToString());
            }, iter: 10_000);
        }

        [Test]
        public void Same_input_produces_byte_identical_output_on_a_second_run()
        {
            RandomPointClouds.Sample(points =>
            {
                ConvexHullOutcome first = TryCompute(points);
                ConvexHullOutcome second = TryCompute(points);

                Assert.That(first.Threw, Is.EqualTo(second.Threw));
                if (!first.Threw)
                {
                    Assert.That(first.Vertices, Is.EqualTo(second.Vertices));
                    Assert.That(first.Indices, Is.EqualTo(second.Indices));
                    Assert.That(first.Volume, Is.EqualTo(second.Volume));
                }
            }, iter: 2_000);
        }

        private readonly record struct ConvexHullOutcome(bool Threw, Vector3[]? Vertices, int[]? Indices, double Volume);

        private static ConvexHullOutcome TryCompute(Vector3[] points)
        {
            try
            {
                var hull = HullForge.ConvexHull.Compute(points);
                return new ConvexHullOutcome(false, hull.Vertices.ToArray(), hull.Indices.ToArray(), hull.Volume);
            }
            catch (ArgumentException)
            {
                return new ConvexHullOutcome(true, null, null, 0.0);
            }
        }
    }
}
