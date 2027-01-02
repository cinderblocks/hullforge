using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HullForge.Cli
{
    /// <summary>Writes a <see cref="DecompositionResult"/> to an .obj or .json file, the format selected by the output path's extension.</summary>
    internal static class HullOutputWriter
    {
        public static void Write(string path, TriangleMesh input, DecompositionResult result)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            switch (extension)
            {
                case ".obj":
                    WriteObj(path, result);
                    break;
                case ".json":
                    WriteJson(path, input, result);
                    break;
                default:
                    throw new NotSupportedException($"'{extension}' is not a supported output format; use .obj or .json.");
            }
        }

        private static void WriteObj(string path, DecompositionResult result)
        {
            var sb = new StringBuilder();
            sb.Append("# HullForge decomposition: ").Append(result.Hulls.Count).Append(" hull(s)\n");

            int vertexOffset = 0;
            for (int h = 0; h < result.Hulls.Count; h++)
            {
                ConvexHull hull = result.Hulls[h];
                ReadOnlySpan<Vector3> vertices = hull.Vertices.Span;
                ReadOnlySpan<int> indices = hull.Indices.Span;

                sb.Append("g hull").Append(h.ToString(CultureInfo.InvariantCulture)).Append('\n');
                foreach (Vector3 v in vertices)
                {
                    sb.Append("v ")
                        .Append(Format(v.X)).Append(' ')
                        .Append(Format(v.Y)).Append(' ')
                        .Append(Format(v.Z)).Append('\n');
                }

                for (int t = 0; t < indices.Length; t += 3)
                {
                    sb.Append("f ")
                        .Append((vertexOffset + indices[t] + 1).ToString(CultureInfo.InvariantCulture)).Append(' ')
                        .Append((vertexOffset + indices[t + 1] + 1).ToString(CultureInfo.InvariantCulture)).Append(' ')
                        .Append((vertexOffset + indices[t + 2] + 1).ToString(CultureInfo.InvariantCulture)).Append('\n');
                }

                vertexOffset += vertices.Length;
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static string Format(float value) => value.ToString("G9", CultureInfo.InvariantCulture);

        private static void WriteJson(string path, TriangleMesh input, DecompositionResult result)
        {
            var dto = new ResultDto
            {
                InputTriangleCount = input.TriangleCount,
                HullCount = result.Hulls.Count,
                VolumeErrorPercent = result.Statistics.VolumeErrorPercent,
                Hulls = new List<HullDto>(result.Hulls.Count),
            };

            foreach (ConvexHull hull in result.Hulls)
            {
                var vertices = new List<float[]>(hull.Vertices.Length);
                foreach (Vector3 v in hull.Vertices.Span)
                {
                    vertices.Add(new[] { v.X, v.Y, v.Z });
                }

                dto.Hulls.Add(new HullDto
                {
                    Vertices = vertices,
                    Volume = hull.Volume,
                    Centroid = new[] { hull.Centroid.X, hull.Centroid.Y, hull.Centroid.Z },
                });
            }

            string json = JsonSerializer.Serialize(dto, SerializerOptions);
            File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            WriteIndented = true,
        };

        private sealed class ResultDto
        {
            [JsonPropertyName("inputTriangleCount")]
            public int InputTriangleCount { get; set; }

            [JsonPropertyName("hullCount")]
            public int HullCount { get; set; }

            [JsonPropertyName("volumeErrorPercent")]
            public double VolumeErrorPercent { get; set; }

            [JsonPropertyName("hulls")]
            public List<HullDto> Hulls { get; set; } = new();
        }

        private sealed class HullDto
        {
            [JsonPropertyName("vertices")]
            public List<float[]> Vertices { get; set; } = new();

            [JsonPropertyName("volume")]
            public double Volume { get; set; }

            [JsonPropertyName("centroid")]
            public float[] Centroid { get; set; } = Array.Empty<float>();
        }
    }
}
