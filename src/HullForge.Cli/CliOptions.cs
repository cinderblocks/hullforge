using System;
using System.Collections.Generic;
using System.Globalization;

namespace HullForge.Cli
{
    /// <summary>Parsed command-line arguments for <c>hullforge decompose</c>.</summary>
    internal sealed class CliOptions
    {
        public string InputPath { get; private set; } = string.Empty;
        public string OutputPath { get; private set; } = string.Empty;
        public bool Report { get; private set; }
        public bool SecondLife { get; private set; }
        public string? PhysicsConvexOutputPath { get; private set; }

        public int MaxHulls { get; private set; } = DecompositionOptions.Default.MaxHulls;
        public int MaxVerticesPerHull { get; private set; } = DecompositionOptions.Default.MaxVerticesPerHull;
        public int Resolution { get; private set; } = DecompositionOptions.Default.Resolution;
        public double ErrorTolerancePercent { get; private set; } = DecompositionOptions.Default.MinVolumeErrorPercent;
        public int MaxRecursionDepth { get; private set; } = DecompositionOptions.Default.MaxRecursionDepth;
        public int MinEdgeLength { get; private set; } = DecompositionOptions.Default.MinEdgeLength;
        public FillMode FillMode { get; private set; } = DecompositionOptions.Default.FillMode;
        public bool FindBestPlane { get; private set; } = DecompositionOptions.Default.FindBestPlane;
        public bool ShrinkWrap { get; private set; } = DecompositionOptions.Default.ShrinkWrap;
        public int Threads { get; private set; } = DecompositionOptions.Default.MaxDegreeOfParallelism;

        public const string HelpText =
            """
            hullforge decompose <in.obj|in.gltf|in.glb> --out <hulls.obj|hulls.json> [options]

            Decomposes a triangle mesh into approximate convex hulls.

            Required:
              --out <file>              Write the decomposition to this file. The extension
                                        selects the format: .obj (a combined mesh, one OBJ
                                        group per hull) or .json (hulls, volumes, and
                                        statistics).

            Core options:
              --max-hulls <n>           Merge phase target hull count. Default 64.
              --max-vertices <n>        Vertex cap per output hull. Default 64.
              --resolution <n>          Voxel budget. Default 400000.
              --error-tolerance <pct>   Volume error percent a split stops at. Default 1.
              --max-recursion-depth <n> Recursive split depth limit. Default 10.
              --min-edge-length <n>     Smallest voxel edge a split still divides. Default 2.
              --fill-mode <mode>        flood, surface, or raycast. Default flood.
              --find-best-plane         Search for the lowest-concavity split plane instead
                                        of always splitting at the midpoint. Off by default.
              --no-shrink-wrap          Skip projecting hull vertices onto the source mesh.
                                        Shrink-wrap is on by default.
              --threads <n>             Worker count; 0 uses every processor. Default 0.

            Second Life:
              --sl                      Clamp --max-hulls and --max-vertices to the grid's
                                        256/256 limits and also write a physics_convex block
                                        (the format the mesh uploader writes) to
                                        --physics-convex-out, or <out>.physics_convex next to
                                        --out when that is not given.
              --physics-convex-out <f>  Where to write the physics_convex block. Implies --sl.

            Other:
              --report                  Print a hull count, vertex count, and volume error
                                        summary to standard output.
              -h, --help                Show this and exit.

            Exit codes: 0 success, 1 bad arguments, 2 the input file could not be loaded,
            3 decomposition failed or was cancelled.
            """;

        public static bool TryParse(string[] args, out CliOptions options, out IReadOnlyList<string> errors)
        {
            var result = new CliOptions();
            var problems = new List<string>();
            string? input = null;

            int i = 0;
            while (i < args.Length)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--out":
                        result.OutputPath = RequireValue(args, ref i, "--out", problems);
                        break;
                    case "--max-hulls":
                        result.MaxHulls = RequireInt(args, ref i, "--max-hulls", problems);
                        break;
                    case "--max-vertices":
                        result.MaxVerticesPerHull = RequireInt(args, ref i, "--max-vertices", problems);
                        break;
                    case "--resolution":
                        result.Resolution = RequireInt(args, ref i, "--resolution", problems);
                        break;
                    case "--error-tolerance":
                        result.ErrorTolerancePercent = RequireDouble(args, ref i, "--error-tolerance", problems);
                        break;
                    case "--max-recursion-depth":
                        result.MaxRecursionDepth = RequireInt(args, ref i, "--max-recursion-depth", problems);
                        break;
                    case "--min-edge-length":
                        result.MinEdgeLength = RequireInt(args, ref i, "--min-edge-length", problems);
                        break;
                    case "--fill-mode":
                        result.FillMode = RequireFillMode(args, ref i, problems);
                        break;
                    case "--find-best-plane":
                        result.FindBestPlane = true;
                        i++;
                        break;
                    case "--no-shrink-wrap":
                        result.ShrinkWrap = false;
                        i++;
                        break;
                    case "--threads":
                        result.Threads = RequireInt(args, ref i, "--threads", problems);
                        break;
                    case "--sl":
                        result.SecondLife = true;
                        i++;
                        break;
                    case "--physics-convex-out":
                        result.PhysicsConvexOutputPath = RequireValue(args, ref i, "--physics-convex-out", problems);
                        result.SecondLife = true;
                        break;
                    case "--report":
                        result.Report = true;
                        i++;
                        break;
                    case "decompose":
                        i++;
                        break;
                    default:
                        if (arg.StartsWith("--", StringComparison.Ordinal))
                        {
                            problems.Add($"Unknown option '{arg}'.");
                            i++;
                        }
                        else if (input is null)
                        {
                            input = arg;
                            i++;
                        }
                        else
                        {
                            problems.Add($"Unexpected argument '{arg}'.");
                            i++;
                        }

                        break;
                }
            }

            if (input is null)
            {
                problems.Add("An input file is required.");
            }
            else
            {
                result.InputPath = input;
            }

            if (string.IsNullOrEmpty(result.OutputPath))
            {
                problems.Add("--out is required.");
            }
            else
            {
                string extension = System.IO.Path.GetExtension(result.OutputPath).ToLowerInvariant();
                if (extension != ".obj" && extension != ".json")
                {
                    problems.Add($"--out must end in .obj or .json, got '{result.OutputPath}'.");
                }
            }

            if (result.SecondLife)
            {
                // The grid's own hard limits (the mesh asset format's HullList is one byte per hull, whose
                // value 0 means 256) - not a reference to HullForge.LibreMetaverse's MeshPhysicsLimits,
                // which this project deliberately does not depend on (see HullForge.Cli.csproj).
                result.MaxHulls = Math.Min(result.MaxHulls, PhysicsConvexWriter.MaxHulls);
                result.MaxVerticesPerHull = Math.Min(result.MaxVerticesPerHull, PhysicsConvexWriter.MaxVerticesPerHull);
            }

            options = result;
            errors = problems;
            return problems.Count == 0;
        }

        private static string RequireValue(string[] args, ref int i, string name, List<string> problems)
        {
            if (i + 1 >= args.Length)
            {
                problems.Add($"{name} requires a value.");
                i++;
                return string.Empty;
            }

            string value = args[i + 1];
            i += 2;
            return value;
        }

        private static int RequireInt(string[] args, ref int i, string name, List<string> problems)
        {
            string value = RequireValue(args, ref i, name, problems);
            if (value.Length == 0)
            {
                return 0;
            }

            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                problems.Add($"{name} expects an integer, got '{value}'.");
            }

            return parsed;
        }

        private static double RequireDouble(string[] args, ref int i, string name, List<string> problems)
        {
            string value = RequireValue(args, ref i, name, problems);
            if (value.Length == 0)
            {
                return 0;
            }

            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                problems.Add($"{name} expects a number, got '{value}'.");
            }

            return parsed;
        }

        private static FillMode RequireFillMode(string[] args, ref int i, List<string> problems)
        {
            string value = RequireValue(args, ref i, "--fill-mode", problems);
            switch (value.ToLowerInvariant())
            {
                case "flood": return FillMode.FloodFill;
                case "surface": return FillMode.SurfaceOnly;
                case "raycast": return FillMode.Raycast;
                case "":
                    return FillMode.FloodFill;
                default:
                    problems.Add($"--fill-mode expects flood, surface, or raycast, got '{value}'.");
                    return FillMode.FloodFill;
            }
        }
    }
}
