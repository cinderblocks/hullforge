using System;
using System.IO;
using HullForge.Reference;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests.Reference
{
    /// <summary>
    /// Not a test: a run-by-hand generator for the OBJ fixtures <c>tools/reference-vhacd</c> dumps
    /// native-V-HACD goldens from (DESIGN.md section 7.3). Run once whenever the fixture set changes;
    /// the committed output under <c>tools/reference-vhacd/fixtures</c> is what both the native harness
    /// and <see cref="GoldenComparisonTests"/> read, so they see byte-identical geometry (see
    /// <see cref="ObjMesh"/>'s own doc comment).
    /// </summary>
    [TestFixture]
    [Explicit("Writes committed fixture files; run by hand after changing the fixture set, not on every test pass.")]
    public class GoldenFixtureExport
    {
        [Test]
        public void Write_every_reference_fixture()
        {
            string repoRoot = FindRepoRoot();
            string fixturesDir = Path.Combine(repoRoot, "tools", "reference-vhacd", "fixtures");
            Directory.CreateDirectory(fixturesDir);

            foreach (string name in GoldenComparisonTests.FixtureNames)
            {
                TriangleMesh mesh = GoldenComparisonTests.Fixture(name);
                ObjMesh.Write(Path.Combine(fixturesDir, name + ".obj"), mesh);
            }
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "HullForge.slnx")))
            {
                dir = dir.Parent;
            }

            return dir?.FullName ?? throw new DirectoryNotFoundException("Could not find HullForge.slnx above the test output directory.");
        }
    }
}
