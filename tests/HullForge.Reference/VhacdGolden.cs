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

        /// <summary>The <c>m_maxConvexHulls</c> cap this run actually used. Absent (0) in a golden dumped before M6 added merging: those are all the unmerged case, equivalent to <see cref="int.MaxValue"/>.</summary>
        [JsonPropertyName("maxConvexHulls")]
        public long MaxConvexHulls { get; set; }

        /// <summary>The hull count V-HACD produced before its merge phase ran - always from a second, always-unmerged pass when <see cref="MaxConvexHulls"/> is finite, since the public interface does not retain the pre-merge set once Compute() has merged it away. What DESIGN.md's M5 acceptance compares against, and a merged golden's own honest baseline.</summary>
        [JsonPropertyName("hullCountBeforeMerge")]
        public int HullCountBeforeMerge { get; set; }

        /// <summary>The hull count actually dumped in <see cref="Hulls"/>: equal to <see cref="HullCountBeforeMerge"/> when unmerged, smaller when the merge phase ran. Absent (0) in a golden dumped before M6 added this field, same as <see cref="MaxConvexHulls"/>.</summary>
        [JsonPropertyName("hullCount")]
        public int HullCount { get; set; }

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
