using System;
using HullForge.Reference;
using HullForge.Tests.Fixtures;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Reference
{
    /// <summary>
    /// Compares <see cref="VhacdDecomposer"/>'s post-merge hull count against goldens dumped from
    /// native V-HACD 4.1 with its merge phase actually running (<c>tools/reference-vhacd -m</c>;
    /// DESIGN.md section 10's M6 entry). Only the fixtures whose <em>unmerged</em> golden exceeds
    /// <see cref="DecompositionOptions.Default"/>'s <c>MaxHulls</c> (64) are covered here - on the
    /// others, the merge phase never runs at this cap, so they would test nothing past what
    /// <see cref="GoldenComparisonTests"/> already does.
    /// </summary>
    [TestFixture]
    public class MergedGoldenComparisonTests
    {
        public static readonly string[] FixtureNames =
        {
            nameof(MeshFixtures.BoxWithHole), nameof(MeshFixtures.HollowCylinder),
            nameof(MeshFixtures.Sphere), nameof(MeshFixtures.Torus),
        };

        public static TriangleMesh Fixture(string name) => name switch
        {
            nameof(MeshFixtures.BoxWithHole) => MeshFixtures.BoxWithHole(),
            nameof(MeshFixtures.HollowCylinder) => MeshFixtures.HollowCylinder(),
            nameof(MeshFixtures.Sphere) => MeshFixtures.Sphere(),
            nameof(MeshFixtures.Torus) => MeshFixtures.Torus(),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

        [TestCaseSource(nameof(FixtureNames))]
        public void Merged_hull_count_matches_the_native_golden_at_the_default_MaxHulls(string fixtureName)
        {
            VhacdGolden golden = GoldenFixtures.LoadMergedGolden(fixtureName);
            TriangleMesh mesh = GoldenFixtures.LoadFixture(fixtureName);

            var options = new DecompositionOptions
            {
                Resolution = golden.Resolution,
                MinVolumeErrorPercent = golden.MinVolumeErrorPercent,
                MaxRecursionDepth = golden.MaxRecursionDepth,
                ShrinkWrap = golden.ShrinkWrap,
                FillMode = (FillMode)Enum.Parse(typeof(FillMode), golden.FillMode),
                MaxVerticesPerHull = golden.MaxVerticesPerHull,
                MinEdgeLength = golden.MinEdgeLength,
                FindBestPlane = golden.FindBestPlane,
                // Narrows safely only because every golden under goldens-merged/ was dumped with -m:
                // an unmerged one's 0xFFFFFFFF would wrap to -1 here and fail loudly in Validate().
                MaxHulls = (int)golden.MaxConvexHulls,
            };

            var decomposer = new VhacdDecomposer();
            DecompositionResult result = decomposer.Decompose(mesh, options);

            // The pre-merge baseline is a pure function of the voxelizer and recursive split, neither
            // of which M6 touches; this only re-confirms GoldenComparisonTests' own check still holds
            // under these same options before trusting the merged comparisons below.
            Assert.That(result.Statistics.HullCountBeforeMerge, Is.EqualTo(golden.HullCountBeforeMerge),
                $"[{fixtureName}] pre-merge hull count should match the native golden.");

            // Both decomposers merge down from the same pre-merge set with the same cap, so reaching
            // the same count is structurally guaranteed (each successful merge reduces it by exactly
            // one; the queue cannot plausibly exhaust first) - it catches a count/off-by-one defect,
            // nothing about whether the cost function or merge order is actually right.
            Assert.That(result.Hulls.Count, Is.EqualTo(golden.HullCount),
                $"[{fixtureName}] post-merge hull count should match the native golden.");

            // The real check: total merged volume, order-insensitive so the merge queue's tie-break on
            // (idA, idB) - a deliberate, documented divergence from std::priority_queue's own
            // unspecified tie order among exactly-equal concavities (Merge.cs's header) - cannot flake
            // it. Merging the wrong pairs inflates total volume materially, so this does catch a wrong
            // cost function or a broken fast-cost path even when the count above matches trivially.
            double nativeVolume = 0;
            foreach (VhacdGoldenHull hull in golden.Hulls)
            {
                nativeVolume += hull.Volume;
            }

            double hullForgeVolume = 0;
            foreach (HullForge.ConvexHull hull in result.Hulls)
            {
                hullForgeVolume += hull.Volume;
            }

            TestContext.Out.WriteLine($"[{fixtureName}] total merged volume: native={nativeVolume:G17} hullforge={hullForgeVolume:G17} " +
                $"delta={(hullForgeVolume - nativeVolume) / nativeVolume * 100.0:F4}%");
            Assert.That(hullForgeVolume, Is.EqualTo(nativeVolume).Within(2.0).Percent,
                $"[{fixtureName}] total merged hull volume should match the native golden within DESIGN.md section 7.3's tolerance.");
        }
    }
}
