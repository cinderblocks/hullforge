# HullForge benchmarks

Run by hand (`dotnet run --project benchmarks/HullForge.Benchmarks -c Release`),
not in CI, per DESIGN.md section 10's M11 acceptance ("benchmark results
table committed ... with machine description; no regression gate yet
(numbers only)"). Re-run and replace this file's numbers if a later
milestone changes `VhacdDecomposer`, `Merge`, or `WorkScheduler` in a way
that could move them.

## Machine

- BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10251)
- Intel Core i9-10850K CPU 3.60GHz, 1 CPU, 20 logical and 10 physical cores
- .NET SDK 11.0.101; benchmark host runtime .NET 8.0.34, X64 RyuJIT x86-64-v3

## Methodology

`benchmarks/HullForge.Benchmarks/DecompositionBenchmarks.cs` runs
`ConvexDecomposition.Default.Decompose` across the matrix DESIGN.md section
7.6 names: mesh (Box, Torus, a ~65k-vertex UV sphere - `Sphere65k`) x voxel
resolution (the Second Life viewer's Low/200,000 and Normal/400,000
presets) x thread count (1, and 0 meaning every processor). All other
`DecompositionOptions` are left at their defaults (`MaxHulls` 64, etc.).
`[MemoryDiagnoser]` tracks allocations.

A single decomposition costs anywhere from ~0.1s (Box) to several seconds
(Sphere65k, Normal resolution, 1 thread) - too expensive to run at
BenchmarkDotNet's default iteration counts and auto-detected unroll factor
by hand in one sitting. The job is configured down deliberately
(`RunStrategy.Monitoring`, `LaunchCount=1`, `WarmupCount=1`,
`IterationCount=3`, `UnrollFactor=1`: one real invocation per iteration, no
pilot stage guessing an unroll factor) rather than left at the defaults.
This trades statistical confidence for a bounded run time, which matches
the acceptance bar ("numbers only", no regression gate) - the Error/StdDev
columns below are wide for the cheaper cases as a direct result and should
not be read as precise. For the same reason, BenchmarkDotNet's own
`MinIterationTime` warning fires on the two Box cases (observed minimum
iteration ~57-60ms, under its recommended 100ms floor): expected given
`UnrollFactor=1` on an operation this cheap, not a sign of a bad measurement.

## Results

| Mesh | Resolution | Threads | Mean | Allocated |
|---|---|---|---:|---:|
| Box | 200,000 | all | 103.0 ms | 86.7 MB |
| Box | 200,000 | 1 | 106.5 ms | 86.7 MB |
| Box | 400,000 | all | 130.2 ms | 145.5 MB |
| Box | 400,000 | 1 | 148.1 ms | 145.5 MB |
| Torus | 200,000 | all | 706.3 ms | 1,353.6 MB |
| Torus | 200,000 | 1 | 1,907.6 ms | 1,351.2 MB |
| Torus | 400,000 | all | 996.8 ms | 1,909.0 MB |
| Torus | 400,000 | 1 | 2,619.0 ms | 1,906.3 MB |
| Sphere65k | 200,000 | all | 2,076.2 ms | 2,391.1 MB |
| Sphere65k | 200,000 | 1 | 4,199.9 ms | 2,389.0 MB |
| Sphere65k | 400,000 | all | 2,533.3 ms | 3,412.9 MB |
| Sphere65k | 400,000 | 1 | 5,545.0 ms | 3,410.7 MB |

("all" is every logical processor on the machine above - 20.)

## Observations

- **All-processors beats 1 thread on every mesh that has real parallel work
  to do**, consistent with M7's own ~2x target on `SphereHighRes` (measured
  there at default options, not this matrix): Torus ~1.9-2.7x, Sphere65k
  ~1.8-2.2x. Box barely changes (103ms vs 106ms, 130ms vs 148ms) because a
  box decomposes to very few hulls - there is almost nothing to split or
  merge in parallel, so the two thread counts measure close to the same
  single-threaded critical path (voxelization, which is not one of the
  three parallel sites - see the M7 STATUS.md entry).
- **Allocations scale with mesh complexity, not just voxel resolution, and
  are large in absolute terms**: Box allocates ~87-146 MB per decomposition,
  Torus ~1.3-1.9 GB, Sphere65k ~2.4-3.4 GB - and every case triggers Gen2
  collections (visible in the raw BenchmarkDotNet output this table is
  summarized from), meaning full GCs during a single decomposition, not
  just cheap Gen0 churn. This is the "allocation budget" DESIGN.md's M11
  goal asks to document: a caller decomposing a 65k-vertex mesh at Normal
  resolution should expect on the order of 3-4 GB of managed allocation
  and multiple full GCs per call, today. No attempt was made this milestone
  to reduce it (out of scope per the acceptance bar: numbers only, no
  regression gate) - worth a look in a future milestone if allocation
  pressure on a large scene (many meshes decomposed in sequence, as
  Radegast/M13 would do) turns out to matter in practice.
