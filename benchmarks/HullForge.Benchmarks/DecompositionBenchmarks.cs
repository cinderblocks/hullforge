using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Jobs;

namespace HullForge.Benchmarks
{
    /// <summary>
    /// DESIGN.md section 7.6's benchmark matrix: box, torus, a ~65k-vertex sphere, at the Second
    /// Life viewer's Low (200,000) and Normal (400,000) voxel-resolution presets, at 1 thread and
    /// at every processor. <see cref="MemoryDiagnoserAttribute"/> tracks allocations per
    /// DESIGN.md section 10's M11 goal.
    /// </summary>
    [Config(typeof(BenchmarkConfig))]
    [MemoryDiagnoser]
    public class DecompositionBenchmarks
    {
        public enum MeshKind
        {
            Box,
            Torus,
            Sphere65k,
        }

        [ParamsAllValues]
        public MeshKind Mesh;

        [Params(200_000, 400_000)]
        public int Resolution;

        /// <summary>0 means every processor, matching <see cref="DecompositionOptions.MaxDegreeOfParallelism"/>'s own convention.</summary>
        [Params(1, 0)]
        public int Threads;

        private TriangleMesh _mesh = null!;

        [GlobalSetup]
        public void Setup()
        {
            _mesh = Mesh switch
            {
                MeshKind.Box => BenchmarkFixtures.Box(),
                MeshKind.Torus => BenchmarkFixtures.Torus(),
                MeshKind.Sphere65k => BenchmarkFixtures.SphereHighRes(),
                _ => throw new System.ArgumentOutOfRangeException(),
            };
        }

        [Benchmark]
        public DecompositionResult Decompose()
        {
            var options = new DecompositionOptions
            {
                Resolution = Resolution,
                MaxDegreeOfParallelism = Threads,
            };

            return ConvexDecomposition.Default.Decompose(_mesh, options);
        }

        // A decomposition run costs anywhere from milliseconds (Box) to several seconds
        // (Sphere65k at Normal resolution, 1 thread); BenchmarkDotNet's default job targets many
        // more iterations than is practical to run by hand for a workload this expensive, and
        // would also try to auto-unroll multiple invocations per iteration, multiplying that cost
        // further. RunStrategy.Monitoring plus an explicit UnrollFactor of 1 is BenchmarkDotNet's
        // own recommended combination for exactly this case (one real invocation per iteration,
        // no pilot stage guessing an unroll factor); the iteration/warmup counts are cut down
        // further still, since DESIGN.md's M11 acceptance asks only for numbers, not a regression
        // gate with statistical rigor behind it.
        private sealed class BenchmarkConfig : ManualConfig
        {
            public BenchmarkConfig()
            {
                AddJob(Job.Default
                    .WithStrategy(RunStrategy.Monitoring)
                    .WithLaunchCount(1)
                    .WithWarmupCount(1)
                    .WithIterationCount(3)
                    .WithUnrollFactor(1));
            }
        }
    }
}
