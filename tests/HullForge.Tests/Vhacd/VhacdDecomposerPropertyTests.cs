using System;
using System.Collections.Generic;
using System.Numerics;
using CsCheck;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Vhacd
{
    /// <summary>
    /// DESIGN.md section 7.4's first property-test bullet, not yet covered by any other test in
    /// this suite as of M11: random closed meshes (convex polytopes, unions of boxes) keep volume
    /// error under tolerance. The other two bullets in that section (random corruptions;
    /// determinism) are already covered elsewhere - <see cref="HullForge.Tests.Geometry.MeshRepairPropertyTests"/>
    /// for corruptions, and this package's own decomposer-level determinism tests
    /// (<see cref="VhacdDecomposerTests"/>, M5-M7) for determinism - so this file adds only what
    /// was missing.
    ///
    /// The tolerances below are deliberately loose, and that is itself a finding worth recording,
    /// not a weak test: an early version of this file assumed a genuinely convex or near-convex
    /// input should decompose with volume error near zero at default options, and that assumption
    /// was false. `VoxelHull`'s per-patch completion test (`IsComplete`, comparing a voxel patch's
    /// own convex-hull volume against its literal filled-voxel volume) and the final reported
    /// <see cref="DecompositionStatistics.VolumeErrorPercent"/> (comparing the output hull set's
    /// volume against the true continuous input mesh volume) measure different things, and even a
    /// single already-convex box with no splitting at all (1 hull out) can show several percent of
    /// the latter at default Resolution, purely from the voxelize/shrink-wrap/rescale round trip's
    /// own quantization - non-monotonically in the box's aspect ratio, not a smooth "more skew,
    /// more error" trend (confirmed directly: half-extents (1,1,1) and (1,1,10) both measured
    /// 0.00%, but (1,1,3) measured 7.20%, at identical Resolution). Randomly placed box unions can
    /// go further still, since a handful of independently placed boxes can legally create real,
    /// substantial concavity (near-touching corners, thin overlap slivers) that needs many hulls to
    /// resolve - not a quantization artifact at all, just genuine geometry a bounded `MaxHulls`
    /// budget cannot always fully resolve. This is a faithfully-ported characteristic of voxel-based
    /// approximate convex decomposition in general (the underlying formula was verified against
    /// native V-HACD's own merged-hull volumes in M6, within 2%, on curated fixtures) - not a
    /// HullForge-specific defect, and not something this property test tries to fix. What it does
    /// verify: across a wide, randomized sample of legal closed meshes, `VolumeErrorPercent` always
    /// stays finite, non-negative, and well short of 100% - the class of regression the M10 sign bug
    /// (a mesh with inverted winding reporting -200% or, in the first attempted fix, +200%) belongs
    /// to, and the class a future regression of similar shape would also belong to.
    /// </summary>
    [TestFixture]
    public class VhacdDecomposerPropertyTests
    {
        // Observed maximum across 150 CsCheck trials on BlobbyPointClouds (see below): 25.87%.
        // Padded generously rather than tightened toward that number, since this is measuring a
        // real, somewhat volatile geometric effect (see the class doc comment), not a tight
        // invariant - the goal is catching a regression an order of magnitude past normal, not
        // flagging ordinary variation.
        private const double ConvexPolytopeTolerancePercent = 50.0;

        // Observed maximum across 150 CsCheck trials on BoundedRatioBoxUnions (see below): 53.37%,
        // from configurations where independently placed boxes create genuine, substantial
        // concavity (not just quantization noise - see the class doc comment). Padded well past
        // that for the same reason as above.
        private const double UnionOfBoxesTolerancePercent = 90.0;

        // Points placed at a random direction and radius (radius within +/-30% of a random overall
        // scale) rather than freely in a cube: this keeps the resulting convex hull's aspect ratio
        // roughly bounded ("blobby") so the property exercises genuine shape randomness without
        // drifting into the kind of extremely thin, needle-like polytope a uniform-cube point cloud
        // can produce at low point counts, which would dominate the measured error with an
        // unrepresentative, far harder case.
        private static readonly Gen<Vector3[]> BlobbyPointClouds =
            Gen.Int[10, 40].SelectMany(count =>
                Gen.Select(
                    Gen.Double[-1.0, 1.0].Array[3].Array[count],
                    Gen.Double[0.7, 1.3].Array[count],
                    Gen.Double[1.0, 10.0])
                .Select(t =>
                {
                    (double[][] directions, double[] radii, double scale) = t;
                    var points = new Vector3[count];
                    for (int i = 0; i < count; i++)
                    {
                        var d = new Vector3((float)directions[i][0], (float)directions[i][1], (float)directions[i][2]);
                        if (d.LengthSquared() < 1e-6f)
                        {
                            d = Vector3.UnitX;
                        }

                        d = Vector3.Normalize(d);
                        points[i] = d * (float)(radii[i] * scale);
                    }

                    return points;
                }));

        [Test]
        public void Decomposing_a_random_convex_polytope_keeps_volume_error_finite_and_bounded()
        {
            BlobbyPointClouds.Sample(points =>
            {
                ConvexHull polytope;
                try
                {
                    polytope = ConvexHull.Compute(points);
                }
                catch (ArgumentException)
                {
                    // A degenerate (coincident/collinear/coplanar) cloud is a documented outcome
                    // of ConvexHull.Compute, not something this property has anything to say about.
                    return;
                }

                var mesh = new TriangleMesh(polytope.Vertices.ToArray(), polytope.Indices.ToArray());
                var decomposer = new VhacdDecomposer();

                DecompositionResult result = decomposer.Decompose(mesh);

                double error = result.Statistics.VolumeErrorPercent;
                Assert.That(double.IsFinite(error), $"{points.Length}-point polytope, {result.Hulls.Count} hull(s) out.");
                Assert.That(error, Is.GreaterThanOrEqualTo(0.0).And.LessThanOrEqualTo(ConvexPolytopeTolerancePercent),
                    $"{points.Length}-point polytope, {result.Hulls.Count} hull(s) out.");
            // A full VhacdDecomposer.Decompose call per trial (unlike the cheap-operation property
            // tests elsewhere in this suite) - measured at ~0.6s/trial on a 20-core workstation, so
            // 300 trials (the first number tried) cost over 3 minutes here alone, and CI runners
            // with fewer cores would cost more still across all 9 OS/SDK matrix jobs. 60 trials
            // keeps this test's own cost in line with the rest of the suite while still sampling
            // broadly given CsCheck's shrinking turns any failure into a minimal repro regardless
            // of how many trials found it.
            }, iter: 60);
        }

        // A base half-extent per box, independently jittered +/-25% per axis: enough randomness in
        // size and proportion to be a genuine property test, while keeping any one box's own aspect
        // ratio bounded (DESIGN.md asks for "unions of boxes", not "unions of arbitrarily thin
        // slabs"). Box placement itself is fully free within a shared region, which is deliberate:
        // that is exactly what lets independently placed boxes create real concavity - near-touching
        // corners, partial overlaps - the way an actual union of separately authored parts would.
        private static readonly Gen<(Vector3 Center, Vector3 HalfExtents)[]> BoundedRatioBoxUnions =
            Gen.Int[1, 4].SelectMany(boxCount =>
                Gen.Select(
                    Gen.Double[-5.0, 5.0].Array[3].Array[boxCount],
                    Gen.Double[0.5, 3.0].Array[boxCount],
                    Gen.Double[0.8, 1.25].Array[3].Array[boxCount])
                .Select(t =>
                {
                    (double[][] centers, double[] baseSizes, double[][] jitters) = t;
                    var boxes = new (Vector3 Center, Vector3 HalfExtents)[boxCount];
                    for (int i = 0; i < boxCount; i++)
                    {
                        boxes[i] = (
                            new Vector3((float)centers[i][0], (float)centers[i][1], (float)centers[i][2]),
                            new Vector3(
                                (float)(baseSizes[i] * jitters[i][0]),
                                (float)(baseSizes[i] * jitters[i][1]),
                                (float)(baseSizes[i] * jitters[i][2])));
                    }

                    return boxes;
                }));

        [Test]
        public void Decomposing_a_random_union_of_boxes_keeps_volume_error_finite_and_bounded()
        {
            BoundedRatioBoxUnions.Sample(boxes =>
            {
                TriangleMesh mesh = BuildUnion(boxes);
                var decomposer = new VhacdDecomposer();

                DecompositionResult result = decomposer.Decompose(mesh);

                double error = result.Statistics.VolumeErrorPercent;
                Assert.That(double.IsFinite(error), $"{boxes.Length} box(es), {result.Hulls.Count} hull(s) out.");
                Assert.That(error, Is.GreaterThanOrEqualTo(0.0).And.LessThanOrEqualTo(UnionOfBoxesTolerancePercent),
                    $"{boxes.Length} box(es), {result.Hulls.Count} hull(s) out.");
            }, iter: 300);
        }

        private static TriangleMesh BuildUnion((Vector3 Center, Vector3 HalfExtents)[] boxes)
        {
            var positions = new List<Vector3>();
            var indices = new List<int>();

            foreach ((Vector3 center, Vector3 halfExtents) in boxes)
            {
                int Corner(int sx, int sy, int sz)
                {
                    positions.Add(center + new Vector3(sx * halfExtents.X, sy * halfExtents.Y, sz * halfExtents.Z));
                    return positions.Count - 1;
                }

                int n000 = Corner(-1, -1, -1), n100 = Corner(1, -1, -1), n010 = Corner(-1, 1, -1), n110 = Corner(1, 1, -1);
                int n001 = Corner(-1, -1, 1), n101 = Corner(1, -1, 1), n011 = Corner(-1, 1, 1), n111 = Corner(1, 1, 1);

                void Quad(int a, int b, int c, int d)
                {
                    indices.Add(a); indices.Add(b); indices.Add(c);
                    indices.Add(a); indices.Add(c); indices.Add(d);
                }

                Quad(n100, n110, n111, n101);
                Quad(n001, n011, n010, n000);
                Quad(n010, n011, n111, n110);
                Quad(n000, n100, n101, n001);
                Quad(n001, n101, n111, n011);
                Quad(n000, n010, n110, n100);
            }

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }
    }
}
