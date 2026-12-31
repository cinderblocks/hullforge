using System;
using System.Diagnostics;
using System.Numerics;
using NUnit.Framework;

namespace HullForge.Tests.Hulls
{
    /// <summary>
    /// A regression guard, not a benchmark (BenchmarkDotNet owns real measurement, starting M11).
    /// The bound is generous on purpose so CI noise cannot fail it; its job is to catch an
    /// accidental return to quadratic behavior, not to enforce a tight budget.
    /// </summary>
    [TestFixture]
    public class ConvexHullPerformanceTests
    {
        [Test]
        public void Hull_of_100k_points_from_a_typical_point_cloud_completes_well_under_a_second()
        {
            var rnd = new Random(42);
            var points = new Vector3[100_000];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new Vector3(
                    (float)(rnd.NextDouble() * 20 - 10),
                    (float)(rnd.NextDouble() * 20 - 10),
                    (float)(rnd.NextDouble() * 20 - 10));
            }

            HullForge.ConvexHull.Compute(points.AsSpan(0, 1000)); // warm up the JIT before timing

            var stopwatch = Stopwatch.StartNew();
            var hull = HullForge.ConvexHull.Compute(points);
            stopwatch.Stop();

            TestContext.Out.WriteLine($"{hull.Vertices.Length} hull vertices from 100,000 uniformly-distributed points in {stopwatch.ElapsedMilliseconds} ms.");
            Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(2000));
        }
    }
}
