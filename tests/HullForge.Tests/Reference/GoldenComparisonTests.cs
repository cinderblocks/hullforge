using System;
using HullForge.Reference;
using HullForge.Tests.Fixtures;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Reference
{
    /// <summary>
    /// Compares <see cref="VhacdDecomposer"/>'s pre-merge hull count against goldens dumped from native
    /// V-HACD 4.1 by <c>tools/reference-vhacd</c> (DESIGN.md section 7.3; M5's acceptance criterion).
    /// Both sides decompose the identical committed OBJ under <c>tools/reference-vhacd/fixtures</c> -
    /// not <see cref="MeshFixtures"/> directly - so a mismatch can never be explained by the two sides
    /// seeing different geometry (see <see cref="ObjMesh"/>).
    /// </summary>
    [TestFixture]
    public class GoldenComparisonTests
    {
        public static readonly string[] FixtureNames =
        {
            nameof(MeshFixtures.Box), nameof(MeshFixtures.ThinPlate), nameof(MeshFixtures.TwoDisjointBoxes),
            nameof(MeshFixtures.StairSteps), nameof(MeshFixtures.Sphere), nameof(MeshFixtures.Torus),
            nameof(MeshFixtures.HollowCylinder), nameof(MeshFixtures.BoxWithHole), nameof(MeshFixtures.LBracket),
            nameof(MeshFixtures.UChannel),
        };

        public static TriangleMesh Fixture(string name) => name switch
        {
            nameof(MeshFixtures.Box) => MeshFixtures.Box(),
            nameof(MeshFixtures.ThinPlate) => MeshFixtures.ThinPlate(),
            nameof(MeshFixtures.TwoDisjointBoxes) => MeshFixtures.TwoDisjointBoxes(),
            nameof(MeshFixtures.StairSteps) => MeshFixtures.StairSteps(),
            nameof(MeshFixtures.Sphere) => MeshFixtures.Sphere(),
            nameof(MeshFixtures.Torus) => MeshFixtures.Torus(),
            nameof(MeshFixtures.HollowCylinder) => MeshFixtures.HollowCylinder(),
            nameof(MeshFixtures.BoxWithHole) => MeshFixtures.BoxWithHole(),
            nameof(MeshFixtures.LBracket) => MeshFixtures.LBracket(),
            nameof(MeshFixtures.UChannel) => MeshFixtures.UChannel(),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };

        [TestCaseSource(nameof(FixtureNames))]
        public void Hull_count_before_merge_matches_the_native_golden(string fixtureName)
        {
            VhacdGolden golden = GoldenFixtures.LoadGolden(fixtureName);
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
                MaxHulls = int.MaxValue, // M5 scope: no merge phase, same as the golden's own forced "else" (unmerged) path.
            };

            var decomposer = new VhacdDecomposer();
            DecompositionResult result = decomposer.Decompose(mesh, options);

            Assert.That(result.Statistics.HullCountBeforeMerge, Is.EqualTo(golden.HullCountBeforeMerge),
                $"[{fixtureName}] pre-merge hull count should match the native golden.");
        }
    }
}
