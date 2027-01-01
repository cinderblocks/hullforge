using System;
using System.IO;

namespace HullForge.Reference
{
    /// <summary>Resolves the committed OBJ fixtures and native-V-HACD goldens, both copied next to this assembly at build time.</summary>
    public static class GoldenFixtures
    {
        private static string BaseDirectory => AppContext.BaseDirectory;

        public static string FixturePath(string name) => Path.Combine(BaseDirectory, "fixtures", name + ".obj");

        public static string GoldenPath(string name) => Path.Combine(BaseDirectory, "goldens", name + ".json");

        /// <summary>A golden dumped with <c>-m</c> set (M6): the native merge phase actually ran, for the fixtures whose unmerged golden exceeds <c>DecompositionOptions.Default.MaxHulls</c>.</summary>
        public static string MergedGoldenPath(string name) => Path.Combine(BaseDirectory, "goldens-merged", name + ".json");

        public static TriangleMesh LoadFixture(string name) => ObjMesh.Load(FixturePath(name));

        public static VhacdGolden LoadGolden(string name) => VhacdGolden.Load(GoldenPath(name));

        public static VhacdGolden LoadMergedGolden(string name) => VhacdGolden.Load(MergedGoldenPath(name));
    }
}
