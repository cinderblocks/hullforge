using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HullForge.Reference
{
    /// <summary>One convex hull's measurements from a native V-HACD run, as dumped by <c>tools/reference-vhacd</c>.</summary>
    public sealed class VhacdGoldenHull
    {
        [JsonPropertyName("vertexCount")]
        public int VertexCount { get; set; }

        [JsonPropertyName("volume")]
        public double Volume { get; set; }
    }

    /// <summary>
    /// One native V-HACD run's result for one fixture and option set, as dumped by
    /// <c>tools/reference-vhacd</c> to a file under <c>tests/HullForge.Reference/goldens</c>. The option
    /// values recorded here are metadata only (for a human comparing a golden against the options a test
    /// used to produce it); loading a golden does not itself construct a <see cref="HullForge.DecompositionOptions"/>.
    /// </summary>
    public sealed class VhacdGolden
    {
        [JsonPropertyName("fixture")]
        public string Fixture { get; set; } = "";

        [JsonPropertyName("resolution")]
        public int Resolution { get; set; }

        [JsonPropertyName("minVolumeErrorPercent")]
        public double MinVolumeErrorPercent { get; set; }

        [JsonPropertyName("maxRecursionDepth")]
        public int MaxRecursionDepth { get; set; }

        [JsonPropertyName("shrinkWrap")]
        public bool ShrinkWrap { get; set; }

        [JsonPropertyName("fillMode")]
        public string FillMode { get; set; } = "";

        [JsonPropertyName("maxVerticesPerHull")]
        public int MaxVerticesPerHull { get; set; }

        [JsonPropertyName("minEdgeLength")]
        public int MinEdgeLength { get; set; }

        [JsonPropertyName("findBestPlane")]
        public bool FindBestPlane { get; set; }

        /// <summary>The hull count V-HACD produced before its merge phase (<c>m_maxConvexHulls</c> set high enough to skip merging entirely): what DESIGN.md's M5 acceptance compares against.</summary>
        [JsonPropertyName("hullCountBeforeMerge")]
        public int HullCountBeforeMerge { get; set; }

        [JsonPropertyName("hulls")]
        public List<VhacdGoldenHull> Hulls { get; set; } = new();

        public static VhacdGolden Load(string path)
        {
            using FileStream stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, VhacdGoldenJsonContext.Default.VhacdGolden)
                   ?? throw new InvalidDataException($"'{path}' deserialized to null.");
        }
    }

    [JsonSerializable(typeof(VhacdGolden))]
    [JsonSerializable(typeof(VhacdGoldenHull))]
    internal sealed partial class VhacdGoldenJsonContext : JsonSerializerContext
    {
    }
}
