using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace HullForge.Cli
{
    internal static class Program
    {
        // internal, not private: HullForge.Cli.Tests' fuzz test (M11) calls this directly in-process
        // rather than spawning the built executable per trial, which matters when the trial count
        // is in the hundreds. Still usable as the assembly's entry point either way.
        internal static int Main(string[] args)
        {
            if (args.Length == 0 || args[0] is "-h" or "--help")
            {
                Console.WriteLine(CliOptions.HelpText);
                return 0;
            }

            if (!CliOptions.TryParse(args, out CliOptions options, out var errors))
            {
                foreach (string error in errors)
                {
                    Console.Error.WriteLine(error);
                }

                Console.Error.WriteLine();
                Console.Error.WriteLine(CliOptions.HelpText);
                return 1;
            }

            TriangleMesh mesh;
            try
            {
                mesh = ModelMeshLoader.Load(options.InputPath, out var diagnostics);
                foreach (var diagnostic in diagnostics)
                {
                    Console.Error.WriteLine($"{diagnostic.Severity} {diagnostic.Code}: {diagnostic.Message}");
                }

                if (mesh.TriangleCount == 0)
                {
                    Console.Error.WriteLine($"'{options.InputPath}' produced no usable geometry.");
                    return 2;
                }
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not load '{options.InputPath}': {ex.Message}");
                return 2;
            }

            var decompositionOptions = new DecompositionOptions
            {
                MaxHulls = options.MaxHulls,
                MaxVerticesPerHull = options.MaxVerticesPerHull,
                Resolution = options.Resolution,
                MinVolumeErrorPercent = options.ErrorTolerancePercent,
                MaxRecursionDepth = options.MaxRecursionDepth,
                MinEdgeLength = options.MinEdgeLength,
                FillMode = options.FillMode,
                FindBestPlane = options.FindBestPlane,
                ShrinkWrap = options.ShrinkWrap,
                MaxDegreeOfParallelism = options.Threads,
            };

            try
            {
                decompositionOptions.Validate();
            }
            catch (ArgumentOutOfRangeException ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }

            // Not System.Threading.Progress<T>: absent a captured SynchronizationContext - true of a
            // console app - it posts each Report() to the thread pool, so lines can print out of order
            // and the final one can be dropped entirely if Main returns before it is dispatched (the
            // same issue STATUS.md records for M5's progress test). SynchronousProgress instead invokes
            // the callback inline, on Decompose's own calling thread.
            var progress = new SynchronousProgress<DecompositionProgress>(p =>
                Console.Error.WriteLine(
                    $"[{p.Stage}] {p.OverallProgress:0.0}% - {p.Operation}"));

            DecompositionResult result;
            try
            {
                result = ConvexDecomposition.Default.Decompose(mesh, decompositionOptions, progress);
            }
            catch (Exception ex) when (ex is ArgumentException or OperationCanceledException)
            {
                Console.Error.WriteLine($"Decomposition failed: {ex.Message}");
                return 3;
            }

            HullOutputWriter.Write(options.OutputPath, mesh, result);

            if (options.SecondLife)
            {
                IReadOnlyList<Vector3> baseHull = BuildBaseHull(mesh);
                string physicsPath = options.PhysicsConvexOutputPath ?? options.OutputPath + ".physics_convex";
                try
                {
                    PhysicsConvexWriter.Write(physicsPath, baseHull, result.Hulls);
                }
                catch (InvalidOperationException ex)
                {
                    Console.Error.WriteLine($"Decomposition failed: {ex.Message}");
                    return 3;
                }
            }

            if (options.Report)
            {
                PrintReport(mesh, result);
            }

            return 0;
        }

        private static IReadOnlyList<Vector3> BuildBaseHull(TriangleMesh mesh)
        {
            try
            {
                ConvexHull hull = ConvexHull.Compute(mesh.Positions.Span, PhysicsConvexWriter.MaxVerticesPerHull);
                return hull.Vertices.ToArray();
            }
            catch (ArgumentException)
            {
                BoundingBox bounds = mesh.Bounds;
                Vector3 min = bounds.Min, max = bounds.Max;
                return new[]
                {
                    new Vector3(min.X, min.Y, min.Z), new Vector3(max.X, min.Y, min.Z),
                    new Vector3(max.X, max.Y, min.Z), new Vector3(min.X, max.Y, min.Z),
                    new Vector3(min.X, min.Y, max.Z), new Vector3(max.X, min.Y, max.Z),
                    new Vector3(max.X, max.Y, max.Z), new Vector3(min.X, max.Y, max.Z),
                };
            }
        }

        private sealed class SynchronousProgress<T>(Action<T> callback) : IProgress<T>
        {
            public void Report(T value) => callback(value);
        }

        private static void PrintReport(TriangleMesh mesh, DecompositionResult result)
        {
            int totalVertices = 0;
            foreach (ConvexHull hull in result.Hulls)
            {
                totalVertices += hull.Vertices.Length;
            }

            Console.WriteLine($"Input triangles: {mesh.TriangleCount.ToString(CultureInfo.InvariantCulture)}");
            Console.WriteLine($"Hulls: {result.Hulls.Count.ToString(CultureInfo.InvariantCulture)}");
            Console.WriteLine($"Total hull vertices: {totalVertices.ToString(CultureInfo.InvariantCulture)}");
            Console.WriteLine($"Volume error: {result.Statistics.VolumeErrorPercent.ToString("0.00", CultureInfo.InvariantCulture)}%");
        }
    }
}
