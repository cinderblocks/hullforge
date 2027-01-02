# HullForge status

Last updated: 2027-01-02 (M11 complete).

A new session should read `docs/DESIGN.md` first, then this file, and work
on exactly one milestone from DESIGN.md section 10.

## Done

- Phase 0 research and `docs/DESIGN.md`, `docs/STATUS.md`,
  `docs/ADITI-CHECKLIST.md`.
- M1 (repository skeleton): five projects building and testing clean on
  net481/net8.0/net9.0/net10.0 (plus netstandard2.0/2.1 for the core
  library); three packages pack with validation; CI workflow written and
  verified green on GitHub Actions after the repository was pushed to
  `cinderblocks/hullforge` (public). Package icon is the user-supplied
  HullForge badge (gear, anvil, hammer, wireframe polyhedron), cropped
  tightly to its content and squared.
- M2 (geometry foundations and fixtures): `src/HullForge/Geometry/Vec3d.cs`
  (internal double-precision 3-vector) and `PointCloudAnalysis.cs` (closed-
  form 3x3 symmetric eigenvalues, used to test whether a point set spans a
  genuine volume, a plane, a line, or a point). `MeshValidator.Validate` and
  `.Repair` implemented for real: non-finite vertices, out-of-range
  indices, degenerate triangles, duplicate-vertex welding, boundary/non-
  manifold edge counts, and the final flat-or-empty check, all per the
  behavior table in DESIGN.md section 6. Fixture generators in
  `tests/HullForge.Tests/Fixtures/MeshFixtures.cs` for every shape DESIGN.md
  section 7.2 lists (box, thin plate, flat square, two disjoint boxes,
  stair steps, sphere incl. a ~65k-vertex one, torus, hollow cylinder,
  box-with-hole, L-bracket, U-channel, open hemisphere, a NaN-vertex box,
  a degenerate-sliver box), each built from first principles with a
  verified (not just asserted) outward winding. CsCheck-based property
  tests for randomized mesh corruption and repair determinism. All 48 core
  tests pass on net8/9/10, 46 on net481 (CsCheck has no .NET Framework
  support past its old 2.x line, so the two property tests are excluded
  there via a `Compile Remove` on that one file, not a dropped TFM).
- M3 (convex hull): `src/HullForge/Vhacd/Googol.cs` (the 256-bit fixed-
  mantissa exact-arithmetic fallback the orientation predicate needs -
  only the operations that predicate actually calls: construct from
  `double`, `+`, `-`, `*`, convert back to `double`), `NormalMap.cs` (the
  128-direction `ndNormalMap`), and `JerezConvexHull.cs` (the incremental
  hull builder: `ConvexHullFace`, `HullPlane`, the AABB tree for support-
  vertex queries, `CalculateConvexHull3D`). `ConvexHull.Compute` and
  `TryValidate` implemented for real on top. Three deliberate deviations
  from the upstream C++, none changing what hull a given input produces:
  no node/face memory pool (a .NET reference is already pointer-stable, so
  there is nothing to pool); upstream's generic `Sort<T,Compare>` (used
  only to dedupe coincident points before the AABB tree) replaced with
  `Array.Sort` plus an equivalent comparer; `BuildTreeNew`, an alternate
  tree builder upstream's own `#if 1` never selects, not ported. All
  documented in the new files' own headers. 48 new tests (direct `Googol`
  arithmetic checks, hull validity across every M2 fixture plus analytic
  cube/sphere volume, vertex-cap behavior, degenerate-input handling, a
  10,000-trial CsCheck property test over random point clouds, and a
  determinism check) bring the suite to 115 on net8/9/10, 111 on net481.

- M4 (voxelizer and AABB tree): `src/HullForge/Vhacd/AabbTree.cs` (`Bounds3d`,
  the minimal double-precision AABB the tree and voxelizer need, and
  `AabbTree`: median-split build, three `TraceRay` overloads, two
  `GetClosestPointWithinDistance` overloads), `Volume.cs` (`VoxelValue`,
  `Voxel`, and `Volume`: triangle-box voxelization, all three
  `FillMode`s, and the grid-dimension formula), and `VertexIndex.cs`
  (`KdTree`, `KdTreeNode`, `VertexIndex`: vertex welding). Deviations
  from the upstream C++, documented in each file's own header: a full
  `Array.Sort` instead of `std::nth_element` for the median partition
  (the comparer is a strict total order, so the two produce the same
  partition membership); leaf nodes reference a `(FaceOffset, FaceCount)`
  slice of one shared face array instead of a raw pointer into it;
  `PartitionSAH` and `BoundsAABB.SurfaceArea`/`Union`/`Intersects`/`Inflate`
  not ported (upstream's own `BuildRecursive` never calls the first, and
  nothing calls the rest); `Voxel` is three plain `int`s, not upstream's
  10-bit-per-axis packed `uint32_t` (watch for this if M5/M6 turn out to
  read the packed form for a key, not just storage); `std::pow` in the
  grid-dimension formula replaced by a square-root-only exponentiation
  (`Volume.PowFraction`), pinned against the six Second Life resolution
  presets; `KdTreeNode.Search`'s general top-K path not ported, since
  `VertexIndex` only ever asks for the single nearest neighbor; and one
  real sign bug caught and fixed (see Verified below). 35 new tests
  (AABB-tree ray/closest-point checks including barycentric and
  segment-length edge cases; voxel-count conservation, FillMode-specific
  invariants, and the pow-replacement pin across every Second Life
  resolution preset; KdTree welding including a 500-point randomized
  round-trip) bring the suite to 150 on net8/9/10, 146 on net481.

- M5 (recursive decomposition, single-threaded, no merge): `VoxelHull.cs`
  (voxel-box mesh build, split-plane search, concavity raycast, plane
  split, completion test), `ShrinkWrap.cs` (project-then-rebuild), and
  `VhacdDecomposer.cs` (full `Decompose`: repair, center/scale
  normalization, vertex welding, voxelize, recursive split, per-leaf
  shrink-wrap and rescale, statistics, progress). Also: `ConvexHullCore.cs`,
  extracted from `ConvexHull.cs` so the many intermediate hulls one
  decomposition computes internally stay in `Vec3d` throughout instead of
  round-tripping through `Vector3` at every one of them (`ConvexHull.Compute`
  now just widens its input once and narrows the final result once, calling
  into this). Deviations from upstream, none of which change which hulls a
  given input and options produce: the merge phase (`HullTools`, M6) is not
  ported, so `DecompositionOptions.MaxHulls` has no effect yet and every
  recursive-split leaf becomes an output hull; `m_asyncACD`'s thread-pool
  branch (M7) is never built, not merely disabled; `MaxConvexHullFragments`
  is a plain constant, not a public option. Also built this milestone:
  `tools/reference-vhacd` (a CMake harness vendoring upstream's own
  `VHACD.h`, forcing `m_asyncACD=false` and no merge, dumping per-hull
  vertex count and volume to JSON) and `tests/HullForge.Reference` (OBJ
  read/write, the golden JSON schema, path helpers), settling DESIGN.md
  section 12's reference-goldens and test-model questions (see Open
  problems). 10 committed OBJ fixtures and their native-V-HACD goldens
  (Box, BoxWithHole, HollowCylinder, LBracket, Sphere, StairSteps,
  ThinPlate, Torus, TwoDisjointBoxes, UChannel) back a hull-count-before-
  merge comparison test that passes exactly on all 10. 7 new
  `VhacdDecomposer` tests plus the 10-fixture golden comparison bring the
  suite to 175 on net8/9/10, 171 on net481.

- M6 (merge phase and finalization): `src/HullForge/Vhacd/Merge.cs` (cost
  matrix, a hand-rolled binary min-heap standing in for
  `std::priority_queue` since none of net481/netstandard2.0 has
  `System.Collections.Generic.PriorityQueue`, greedy merge down to
  `DecompositionOptions.MaxHulls`, deterministic tie-break on `(idA, idB)`
  per DESIGN.md section 5 rule 2) and the public `HullTools` (`Reduce`,
  `Combine`, `MergeToCount`, `MergeByConcavity`, `Concavity`), implemented
  for real on top of it. `VhacdDecomposer.Decompose` now runs every M5 leaf
  through `Merge.ReduceToMaxCount` before the existing per-hull shrink-wrap/
  rescale loop, so `MaxHulls` finally does something; `Bounds3d` (in
  `AabbTree.cs`) gained `Union`/`Intersects`/`Volume()`/`Inflate` for the
  merge cost matrix's fast (no-combined-hull-built) path. Deviations from
  upstream, none of which change which hulls a given input and options
  merge into beyond exact-concavity-tie ordering (documented in `Merge.cs`'s
  own header): `std::unordered_map<uint32_t, ConvexHull*>` becomes a
  `SortedDictionary<int, Hull>` keyed by the same creation id upstream's own
  `m_meshId` assigns, so the two places upstream iterates that map (the
  re-cost loop and finalization) stop depending on hash order; `Concavity`
  returns `+Infinity` instead of upstream's unguarded `NaN` for a
  zero-reference-volume division. `tools/reference-vhacd` gained a `-m
  <maxConvexHulls>` flag (and, when given, a second always-unmerged
  `Compute()` pass purely to record an honest pre-merge baseline, since the
  public `IVHACD` interface discards the pre-merge hull set once `Compute()`
  has merged it away) to produce goldens with the merge phase actually
  running. New goldens under `tests/HullForge.Reference/goldens-merged/`
  for the four committed fixtures whose *unmerged* hull count exceeds
  `DecompositionOptions.Default.MaxHulls` (64) - BoxWithHole (76),
  HollowCylinder (1401), Sphere (1228), Torus (1561) - back a new
  post-merge hull-count comparison test that passes exactly on all four;
  the other six fixtures never exercise the merge phase at the default cap,
  so a merged golden for them would test nothing past M5's own comparison.
  The merged comparison checks both hull count (structurally guaranteed to
  match once the pre-merge count does, so only an off-by-one-class defect
  would fail it) and total merged volume, order-insensitively, within 2%
  (observed deltas 0.0008%-1.21% across the four) - the volume check is the
  one that would actually catch a wrong cost function or a broken fast-cost
  path. 11 new `HullTools`/`VhacdDecomposer` tests plus the 4-fixture merged
  golden comparison bring the suite to 190 on net8/9/10, 186 on net481.
  DESIGN.md section 10's M6 acceptance also asks for parity "for the five
  open-source-viewer presets" - not implemented, and not deferred quietly:
  that phrase is not enumerated anywhere in DESIGN.md (section 1.2 lists six
  Voxel Resolution presets, not five, and the viewer's Analyze panel has
  five *parameters*, not five named presets), so there is nothing concrete
  to execute against. Merged goldens cover default options only, across the
  four fixtures where merging actually runs at that cap.

- M7 (deterministic parallelism): `src/HullForge/Vhacd/WorkScheduler.cs`, a
  bounded fork-join scheduler - not a port (upstream's own `ThreadPool` is
  explicitly replaced by .NET `Task` per DESIGN.md section 1.4): exactly
  `min(MaxDegreeOfParallelism, itemCount)` `Task.Run` workers pull indices
  off a shared `Interlocked` counter until none remain, each writing only
  to the slot its own index owns in a caller-supplied array, joined via
  `Task.WaitAll` before anything reads those slots - satisfying DESIGN.md
  section 5 rule 3's actual requirements (fixed work list, pre-allocated
  result slots, join before read, no dedicated threads, no statics)
  directly rather than via upstream's own 8-thread pool design. Wired into
  the three sites DESIGN.md names: `VhacdDecomposer.SplitRecursively`'s
  per-level plane-split batch (the completion/safety-valve bookkeeping
  stays strictly sequential; only the actual `PerformPlaneSplit()` calls
  run concurrently - each touches only its own hull's state, confirmed by
  reading `VoxelHull`'s split constructor, which reads only its `parent`'s
  fields, never a sibling's), and `Merge.cs`'s cost matrix and per-merge
  re-cost loop (both now compute each pair's cost into a pre-allocated
  array in parallel, then push into the heap sequentially after the join -
  the heap itself is never touched from more than one thread at a time).
  `HullTools`'s own calls into `Merge` stay pinned at
  `maxDegreeOfParallelism: 1` - M7's DESIGN.md entry scopes out new public
  API, and `HullTools` has no parallelism parameter to honor, so this is a
  scope decision, not an oversight. `WorkScheduler.ForEach` takes an `int`
  count and runs everything below a tiny item-count threshold (2) inline
  regardless of the requested degree - tuned against `SphereHighRes`
  (below, not a guess); `Merge.cs`'s cost-matrix builder guards the one
  place that count could silently overflow (`n` large enough that
  `n*(n-1)/2` exceeds `int.MaxValue`, reachable in principle at
  `VhacdDecomposer`'s own `MaxConvexHullFragments` ceiling) by throwing
  instead of handing `WorkScheduler` a wrapped-negative count. 18 new
  tests (`WorkSchedulerTests` exercising the scheduler directly - every
  index runs exactly once at every degree, cancellation before and during
  a batch, exception propagation, no cross-talk between concurrent
  `ForEach` calls - plus decomposer-level determinism-across-thread-counts,
  a lenient non-regression speed check, and a thread-count-plateau check)
  bring the suite to 209 on net8/9/10, 205 on net481. Cancellation while
  parallel work is in flight is exercised incidentally, not by a new test:
  `Cancellation_stops_within_a_reasonable_time_on_a_large_fixture` (M5) uses
  default options, which now means `MaxDegreeOfParallelism = 0` (all
  processors), and it still passes. DESIGN.md section 10's M7 acceptance
  also asks for "cross-OS hashes committed and checked in CI" - not
  implemented. The existing CI matrix already runs every test (including
  the cross-thread-count determinism check and the merged-golden volume
  comparison) independently on all three OSes, so a silent cross-OS
  divergence would very likely surface as a CI failure on one OS and not
  the others; a *committed* baseline hash plus a dedicated diff step is
  real, separate infrastructure this session did not build, left for a
  later milestone (M11's benchmarking work is the natural home).

- M8 (public API polish and samples): XML doc comments on every public member
  across the core `HullForge` package (`BoundingBox`, `ConvexDecomposition`,
  `ConvexHull`, `DecompositionOptions`, `DecompositionProgress`,
  `DecompositionResult`, `DecompositionStage`, `DecompositionStatistics`,
  `Geometry/MeshRepairOptions`, `Geometry/MeshValidationException`,
  `Geometry/MeshValidationReport`, `HullValidationError`,
  `IConvexDecomposer`, `MeshDiagnostic`, `TriangleMesh`, `Vhacd/VhacdDecomposer`
  - the last two via `<inheritdoc/>` against `IConvexDecomposer`, not
  duplicated prose). `HullForge.csproj`'s `NoWarn` un-suppresses CS1591
  (missing doc comment) and CS1574 (unresolved `<see cref>`) for this
  project only; `HullForge.LibreMetaverse` and `HullForge.Cli` keep the
  inherited suppression from `Directory.Build.props`, since they are still
  stubs (M9/M10). `TreatWarningsAsErrors`, `EnableNETAnalyzers`, and
  `AnalysisLevel=8.0` (pinned to the CI matrix's oldest SDK, not `latest` -
  see Verified below) are likewise scoped to `HullForge.csproj`'s Release
  configuration only, so test-project analyzer warnings and the Debug dev
  loop are unaffected; as of M8 this adds zero findings on top of the doc
  comments. Added `ConvexDecompositionTests.cs` (3 new tests): `Decompose`
  returns hulls synchronously; `DecomposeAsync` returns a task that is
  still running 50ms after the call (proving it does not block the calling
  thread, per DESIGN.md section 10's acceptance); `DecomposeAsync` does not
  deadlock under a hand-rolled single-threaded `SynchronizationContext`
  (a distinct claim from the first - not blocking the caller doesn't by
  itself prove a `Task.Run` wrapper can't deadlock resuming on a captured
  context). New `samples/HullForge.Samples` console project (net8.0, not
  packable) runs the exact call sequence README.md's own Usage section
  shows, against concrete box mesh data instead of the README's
  illustrative undefined `positions`/`indices`; wired into `HullForge.slnx`
  and into CI as a new step that actually runs it (`dotnet run --no-build`),
  gated to the `ubuntu-latest`/`8.0.x` matrix leg specifically, since the
  sample targets net8.0 and only that leg's SDK install guarantees a net8.0
  runtime is present. `DecompositionStatistics`'s existing fields (input
  triangle count, voxel grid dimensions, per-stage elapsed time, volume
  error percent) were reviewed against what M5-M7 already populate and
  what a real caller would want; no new fields were added; the review's
  conclusion is itself recorded here since "adequate, no change" and
  "not reviewed" would otherwise look identical to the next session.
  README's Status section updated (it previously said "not yet functional",
  stale since M5) and a pointer to the new samples project added after the
  Usage block. 3 new tests bring the suite to 212 on net8/9/10, 208 on
  net481.

- M9 (LibreMetaverse adapter): `PhysicsConvexCodec.Encode`/`Decode`/`ReplaceInAsset` and
  `PhysicsShapes.ToTriangleMesh`/`BuildBaseHull`/`Analyze`/`Simplify` implemented for real
  (the other M1-era types in this package - `PhysicsDecomposition`, `AnalyzeOptions`,
  `SimplifyOptions`, `VoxelResolution`, `HavokStyle` - were already fully implemented, not
  stubs, so this milestone's new code is exactly those two classes). Implemented against
  the real LibreMetaverse 3.5.2 source (cloned and read directly, not assumed from
  DESIGN.md's research alone - see Verified below for what that reading settled).
  `ToTriangleMesh` assembles one mesh from every `ModelFace`'s face-local, unrotated,
  untranslated vertices, scaled component-wise by `ModelPrim.Scale` (non-positive clamped
  to 1) - the same rule LibreMetaverse's own internal `ModelPhysics.BaseHull` uses, so the
  two agree on what "the mesh" means. `BuildBaseHull` is `ConvexHull.Compute` capped at
  256 vertices, falling back to the mesh's 8 bounding-box corners on the `ArgumentException`
  a coincident/collinear/coplanar point set throws. `Analyze` maps `AnalyzeOptions` onto
  `DecompositionOptions` (the `VoxelResolution` enum to its literal voxel count - 200k/
  400k/800k/1.2M/1.6M/2M - is the only field that needs a lookup; everything else is a
  direct rename) and calls `ConvexDecomposition.Default.Decompose` plus `BuildBaseHull`.
  `Simplify` recomputes a real `ConvexHull` for each input point list (needed for its
  volume, which `HullTools.MergeToCount`/`MergeByConcavity` require), merges per
  `SimplifyOptions.Method`, then re-caps every surviving hull to
  `MeshPhysicsLimits.MaxVerticesPerHull` with `HullTools.Reduce` (merging can grow a hull
  past whatever cap produced its inputs) before re-validating. One deliberate deviation
  from DESIGN.md section 4.3's literal pseudocode, not a reading of it: `DetailScale` is
  passed straight through as `HullTools.MergeByConcavity`'s `maxConcavity`, not multiplied
  by a reference volume first - `HullTools.Concavity` (M6) already normalizes by reference
  volume internally, and `SimplifyOptions.DetailScale`'s own doc comment (M1: "stays at or
  below this fraction of the mesh's volume") already describes that normalized quantity, so
  multiplying by it again would double-apply the normalization and pass a threshold in the
  wrong units. `docs/LMV-PR.md` drafts DESIGN.md section 2.4's route 1 (a `PhysicsShape`
  hook on `ModelAssetOptions`), written against the real `ModelPrim.CreateAsset`/`BuildAsset`/
  `ModelPhysics.Encode` source rather than guessed, and says plainly where it could not
  verify a detail (`UploadModelAsync`'s `physics_shape_type` line was not read). New
  PackageReferences: `LibreMetaverse.Types` on the adapter itself (needed directly for
  `LibreMetaverse.Vector3`/`Helpers`, not just transitively); `LibreMetaverse.PrimMesher` and
  `LibreMetaverse.Rendering.MeshFoundry` on the test project only (DESIGN.md section 7.2's
  prim fixtures and the section 7.5 decode cross-check, neither a runtime dependency of the
  adapter). Per this session's own decision (asked and answered, since DESIGN.md's M8 entry
  had deferred this "while still stubs"): `HullForge.LibreMetaverse.csproj` now gets the same
  treatment `HullForge.csproj` got in M8 - `NoWarn` un-suppresses CS1591/CS1574 for this
  project specifically (via `Replace`, not append, same reason as M8), and Release gets
  `TreatWarningsAsErrors`/`EnableNETAnalyzers`/`AnalysisLevel=8.0`; zero findings beyond the
  23 distinct members this milestone had to add doc comments to once the gate was armed -
  most on the M1-era types (`AnalyzeOptions`, `HavokStyle`, `SimplifyOptions`,
  `VoxelResolution`), but also `PhysicsConvexCodec.Encode`/`.Decode` and
  `PhysicsShapes.AnalyzeAsync`, written before the gate went on and caught the same way M8's
  own CS1591 count was: by building Release and reading the list, not by assuming new code
  is automatically documented. 16 new tests (`PhysicsShapesTests`, `PhysicsConvexCodecTests`,
  plus one added to the existing `PhysicsDecompositionTests` for the 257-vertex limit
  DESIGN.md section 7.5 names but M1's tests didn't cover) bring the suite to 26 on
  `HullForge.LibreMetaverse.Tests` across net481/net8/9/10 (was 10); `HullForge.Tests` is
  unchanged at 212/208. Two gaps an advisor review caught before commit, both fixed rather
  than left as known gaps: the 256-point hull path (`HullList` byte 0, the encoding's one
  edge case) had no test exercising it, and `SimplifyMethod.DetailScale` - the one branch
  where this milestone deliberately diverges from DESIGN.md's literal pseudocode - had no
  test pinning the chosen behavior at all. Both now do, the latter with concrete
  empirically-measured threshold values on the Torus fixture (0.01 merges nothing, 0.05
  merges to one hull), not asserted from a formula.

- M10 (CLI): `hullforge decompose <in.obj|in.gltf|in.glb> --out <hulls.obj|hulls.json>
  [options]` implemented in full against `src/HullForge.Cli` (previously an empty stub):
  `CliOptions.TryParse`/`HelpText` (every `DecompositionOptions` field as a flag, defaulting
  from `DecompositionOptions.Default`, plus `--sl`/`--physics-convex-out`/`--report`/`--help`),
  `ModelMeshLoader` (dispatches to LibreMetaverse.ModelFormats' `ObjLoader`/`GltfLoader` by
  extension, combining every `ModelPrim`'s faces with a single uniform
  Position+Rotation+Scale transform - correct for both loaders despite their different
  conventions, since `ObjLoader`'s unset-default transform degenerates harmlessly into the
  same general rule `GltfLoader`'s real per-node transform needs), `HullOutputWriter` (.obj/
  .json, `CultureInfo.InvariantCulture` throughout, a hand-rolled OBJ writer and fixed-
  property-order `System.Text.Json` DTOs for both to be byte-deterministic), and `Program.Main`
  orchestrating load -> decompose -> write -> optional `--sl` physics_convex -> optional
  `--report`, with exit codes 0/1/2/3 (success / bad arguments / input load failure /
  decomposition failure or cancellation) per DESIGN.md section 10's acceptance. Explicit
  decision this session (asked and answered, not assumed): DESIGN.md section 2.1's dependency
  table lists `HullForge.Cli` as depending on `HullForge` + `LibreMetaverse.ModelFormats` only,
  not `HullForge.LibreMetaverse` - kept literally. `PhysicsConvexWriter` hand-rolls the
  `physics_convex` block's quantization and `OSDMap` construction directly in `HullForge.Cli`,
  reusing LibreMetaverse's own `Helpers.ZCompressOSD`/`OSDParser` (already transitive through
  `LibreMetaverse.ModelFormats`, now depended on explicitly since they're used directly) rather
  than adding a reference to `HullForge.LibreMetaverse`'s `PhysicsConvexCodec`, which already
  has this logic. This duplicates that logic, on purpose, per that decision; `PhysicsConvexWriter`
  also checks the 256-hull/256-vertex-per-hull limits itself before encoding (matching
  `PhysicsConvexCodec.Encode`'s own `Validate()` call), since `--sl`'s upfront clamp on
  `MaxHulls`/`MaxVerticesPerHull` does not guarantee the merge phase lands at or under either
  cap (`Merge.ReduceToMaxCount` can exit above its target if its queue exhausts first) and
  silently emitting a block the grid would reject is worse than failing with exit code 3.
  Progress reporting reuses the M7/M5 lesson already recorded below (plain `System.Progress<T>`
  reorders or drops callbacks without a captured `SynchronizationContext`, true of a console
  app): `Program.cs` has its own `SynchronousProgress<T>`, invoking inline on `Decompose`'s own
  calling thread, writing `[Stage] pct% - operation` lines to stderr. New CI step ("Run the CLI
  smoke test", same `ubuntu-latest`/`8.0.x` single-leg gating as the samples step, same reason -
  `HullForge.Cli` targets net8.0 only) generates a two-disjoint-box OBJ inline (not committed,
  per DESIGN.md section 7.2/M5's test-model decision), runs the CLI twice, and checks both the
  `--report` hull count and that the two runs' `.json` output is byte-identical - two boxes
  specifically because a single convex shape always decomposes to exactly one hull regardless
  of ordering, so it cannot exercise the "deterministic output across two runs" claim the way a
  genuinely multi-hull result can. Same determinism property re-verified locally beyond CI's one
  fixture: byte-identical `.obj`, `.json`, and `.physics_convex` output across two full runs on
  the two-box fixture (2 hulls), and the CLI's own `physics_convex` output decoded correctly
  through LibreMetaverse's own `MeshFoundry.MeshSubMeshAsConvexHulls` in a disposable one-off
  check (written, run, confirmed, deleted - never committed). Found and fixed along the way, in
  the core `HullForge` package rather than the CLI (see Verified below for the wrong first
  attempt an advisor review caught): `VhacdDecomposer`'s `VolumeErrorPercent` formula did not
  take the mesh volume's magnitude before comparing, so a mesh with inconsistent or globally
  inverted winding (which `MeshValidator` does not check or repair - DESIGN.md section 6's
  table has no such row) reported a large spurious error instead of the true one; this is a
  pre-existing defect the CLI surfaced by accepting less-curated input than the core test
  fixtures, not a CLI bug itself. New test `VolumeErrorPercent_is_unaffected_by_an_inverted_winding_input`
  pins this by comparing the statistic across right-side-out and inverted
  versions of the same mesh, not just asserting non-negative (which the wrong first fix would
  also have passed). README's Status section updated to drop "not yet implemented" for
  `HullForge.LibreMetaverse`/`HullForge.Cli`. 1 new core test (the volume-error regression)
  brings `HullForge.Tests` to 213 on net8/9/10, 209 on net481; `HullForge.LibreMetaverse.Tests`
  is unchanged at 26 (the CLI has its own project but no test project of its own this
  milestone - see Open problems).

- M11 (benchmarks and property-test hardening): `benchmarks/HullForge.Benchmarks` (new project,
  BenchmarkDotNet 0.15.8, net8.0, not packable) runs DESIGN.md section 7.6's named matrix - box,
  torus, a ~65k-vertex sphere, at the Second Life viewer's Low/Normal (200,000/400,000) voxel
  resolutions, at 1 thread and every processor - with `[MemoryDiagnoser]` tracking allocations.
  A deliberately cut-down `RunStrategy.Monitoring` job (`LaunchCount=1`, `WarmupCount=1`,
  `IterationCount=3`, `UnrollFactor=1`) keeps a by-hand run to ~2 minutes rather than the default
  engine's much larger iteration/unroll budget, appropriate since the acceptance bar is "numbers
  only, no regression gate yet" (DESIGN.md section 10), not statistical rigor. Results, methodology,
  and machine description committed to `docs/BENCHMARKS.md`; the biggest finding (all-processors
  beats 1 thread by ~1.8-2.7x on every mesh with real parallel work, consistent with M7's own
  target, and a 65k-vertex mesh at Normal resolution allocates 3-4 GB and triggers multiple full
  GCs per call) is also summarized in a new README "Performance" section, satisfying DESIGN.md's
  "allocation budget documented in README" goal.

  `tests/HullForge.Tests/Vhacd/VhacdDecomposerPropertyTests.cs` (new file) adds DESIGN.md section
  7.4's first property-test bullet, the only one of its three not already covered elsewhere
  (random corruptions: M2's `MeshRepairPropertyTests`; determinism: M5-M7's own decomposer tests):
  random closed meshes - convex polytopes (random points placed by direction and radius, keeping
  the resulting hull's aspect ratio "blobby" rather than letting a uniform-cube point cloud drift
  into thin, needle-like outliers) and unions of 1-4 randomly placed, randomly sized boxes - keep
  `VolumeErrorPercent` finite, non-negative, and well under 100%. Writing this test surfaced a
  real finding, recorded below under Verified rather than hidden behind a loose tolerance chosen
  without explanation: the tolerances are deliberately wide (50%/90%) because a genuinely convex
  input can legitimately report tens of percent of volume error at default `Resolution`, for
  reasons that turned out to have nothing to do with this milestone's earlier M10 sign-bug fix.
  A throwaway investigation file (written, run, findings recorded, then deleted - never
  committed, same pattern M9 used for its own scratch verification) traced this to the
  voxelize/shrink-wrap/rescale round trip's own quantization, confirmed non-monotonic in a box's
  aspect ratio (half-extents (1,1,1) and (1,1,10) both measured 0.00% error at default
  Resolution; (1,1,3), in between, measured 7.20%) rather than a smooth "more skew, more error"
  trend - and confirmed this is not new: the underlying formula is the same one M6 already
  verified against native V-HACD's merged-hull volumes within 2% on curated fixtures, so random,
  less-curated convex input reporting a wider range is a property of the algorithm surfacing under
  broader testing, not a new defect. Tolerances were set from real observed maxima (150-trial
  scratch sweeps: 25.87% for polytopes, 53.37% for box unions) padded generously, not guessed or
  tightened toward a round number. Said plainly, the way M6's entry handled DESIGN.md's
  unexecutable "five open-source-viewer presets" phrase: a 90% tolerance satisfies section 7.4's
  "keep volume error under tolerance" bullet in form, not in the tight-precision spirit a reader
  might assume from that wording - the real content of what this milestone's testing found is in
  the Verified entry below, not in the number 90 itself.

  `tests/HullForge.Cli.Tests` (new project, net8.0 only - it tests `HullForge.Cli`, which is
  net8.0-only itself) adds DESIGN.md's fuzz-loop goal: `Program.Main` (changed from `private` to
  `internal`, with an `InternalsVisibleTo` in `HullForge.Cli.csproj`, so the test calls it
  in-process 200 times instead of spawning the built executable per trial) against a known-good
  OBJ fixture with 1-40 random byte-level mutations, asserting it never throws and always returns
  one of the four documented exit codes. Passed on the first real run: `LibreMetaverse.ImportExport.
  ObjLoader.LoadWithDiagnostics` already converts its own internal parse exceptions
  (`InvalidDataException`, confirmed not an `IOException` subtype, so `Program.cs`'s existing
  catch clause around mesh loading does not need to name it) into `ModelDiagnostic` entries rather
  than throwing, which is exactly what a "diagnostics" load variant is for - `ModelMeshLoader.Load`
  already relies on that contract, it was just never exercised with genuinely malformed bytes
  before this milestone.

  Adding a net8.0-only test project exposed a latent CI bug, fixed here rather than carried
  forward: the existing per-TFM test step ran `dotnet test HullForge.slnx --framework
  $TEST_FRAMEWORK` solution-wide, and on the net9.0/net10.0 legs (and the net481 step) this asked
  VSTest for a build of `HullForge.Cli.Tests` at a framework it does not target, returning exit
  code 1 ("test source file ... was not found") even though every test that actually ran still
  reported "Passed!" - caught by actually running the exact CI command locally, not assumed safe
  because the two pre-existing test projects were unaffected. Fixed by naming
  `tests/HullForge.Tests` and `tests/HullForge.LibreMetaverse.Tests` explicitly in both the main
  step and the net481 step instead of passing the whole `.slnx`; `HullForge.Cli.Tests` gets its
  own new CI step ("Run the CLI fuzz test"), gated to the `ubuntu-latest`/`8.0.x` leg exactly like
  the samples and CLI-smoke-test steps and for the same reason.

  `HullForge.Tests` grows by 2 (the new decomposer property tests) to 215 on net8/9/10, 209 on
  net481 (property tests stay excluded there, same as M2/M3's); `HullForge.LibreMetaverse.Tests`
  unchanged at 26; `HullForge.Cli.Tests` is new, at 1.

## Verified (read from source, fetched, or found by running the code)

- Quantization formula and block layout: `llmodel.cpp` `Decomposition::asLLSD`/`fromLLSD`.
- `HullList` 0 = 256; single `Min`/`Max` domain for base hull and hulls together.
- Base hull during upload is `buildSingleHull` on the physics model, else low, medium, high LOD; box fallback.
- Upload sets `physics_shape_type` 0 (PRIM) when a physics model exists, else 2.
- Official open-source viewer and Firestorm use V-HACD 4.1 with parameters Fill Mode, Voxel Resolution (200k..2M), Num Hulls (1..256, default 8), Num Vertices (3..256, default 32), Error Tolerance (default 1).
- LibreMetaverse writes only `BoundingVerts` (no `HullList`), always sends `physics_shape_type` 2, has no public hook for a decomposition.
- A shared `OutputPath` across projects is unsafe when two assembly names differ only by case (see M1 note below); fixed by giving the CLI its own `AssemblyName`.
- **A hand-packed `long` dictionary key (`(long)a << 32 | b`) for an undirected/directed edge map is a real performance trap, not just a style question.** `long.GetHashCode()` XORs the two 32-bit halves, so it hashes to essentially `a ^ b`; any mesh with a structured index pattern (any grid - a UV sphere's "next ring" edges all differ by a similar delta) collides badly and the `Dictionary` degrades toward O(n) per lookup instead of O(1). Measured on `MeshValidator.Validate` and a topology-check test helper, both using this pattern over a 130k-triangle sphere: ~15s and ~119s respectively. Switching the key to a plain `(int, int)` ValueTuple (whose `GetHashCode` mixes properly) brought both under 100ms - roughly 300x and 1200x faster for the same input. Fixed in `MeshValidator.AddEdge` (shipped code) and the test-only `MeshTopologyAssertions`. **Lesson for later milestones:** never hand-pack two ints into a `long` (or two `int`s into any single integer) as a `Dictionary`/`HashSet` key in this codebase; use a `ValueTuple` or a struct with its own `GetHashCode` via `HashCode.Combine`. This matters even more once V-HACD's own cost-matrix and merge-queue code (M6) and the AABB tree (M4) get ported, since those have the same shape of problem (many structured index pairs) at larger scale.
- The Second Life viewer's degenerate-triangle filter (`min(0.0002, shortest_bbox_side * 0.000002)` compared against a squared-area quantity) is not dimensionally consistent (a length-ish threshold compared against a length^4 quantity) and only "works" in practice because every Second Life prim sits in a narrow, known size range. HullForge's generic core does not port this formula: `MeshRepairOptions.DegenerateAreaFactor` instead compares a triangle's area against `factor * (its own longest edge)^2`, which is properly scale-invariant per triangle and independent of the rest of the mesh. Default is `1e-6`. If the Second Life adapter (M9) ever needs to reproduce the viewer's exact filter for byte-for-byte parity testing, that formula belongs there, applied at the physics mesh's own scale, not in the generic core.
- `System.Index`/`Range` (`arr[^1]`) requires the real `System.Index` type and does **not** fall back to a compiler-synthesized pattern on net481 even for a type with `Count`+indexer (`List<T>`); confirmed by a build error, not assumption. Avoid `^`/`..` anywhere a file might ever need to compile for net481; use `list[list.Count - 1]` etc. Same trap, different BCL member: `Enum.Parse<TEnum>(string)` (the generic overload) also doesn't resolve on net481; use the non-generic `(TEnum)Enum.Parse(typeof(TEnum), value)` anywhere a file might compile for net481.
- `dotnet pack` with `EnablePackageValidation` raises no errors for the current public API across all targeted TFMs.
- GitHub Actions CI (`.github/workflows/ci.yml`) ran successfully on the first real push: all 9 OS/SDK test jobs green including the net481-on-Windows step, Pack succeeded, Publish correctly skipped (push, not a tag).
- **A point the incremental hull builder accepts can later be enclosed by points added after it, and upstream's own `QuickHull::ComputeConvexHull` does not account for this**: `ConvexHull::GetVertexPool()` only ever grows, so a vertex that stops being referenced by any face (because every face touching it got replaced during a later point's insertion) stays in the array upstream copies into its output `m_vertices` regardless. Found via a 10,000-trial CsCheck property test failing `TryValidate` with `NotConvex` on an input whose hull should have passed; traced by hand-checking the Euler characteristic (V=8, F=10 - no closed triangulated 2-manifold can have that combination, since F must equal 2V-4) and then finding one vertex index absent from every face. HullForge's public `ConvexHull.Compute` now compacts the pool to only the vertices `Faces` still references and remaps indices before returning, so this is invisible to callers; documented in `ConvexHull.cs` rather than changed in the ported `JerezConvexHull` itself, since the pool's extra entries are harmless there (nothing re-reads `VertexPool` by index after the fact) and this keeps the port faithful to upstream's own field, just not to its facade's blind copy.
- **Removing "the element whose reference you are already holding" from a `LinkedList<T>` by value, not by node, is an O(n) linear scan, not O(1)** - the same shape of mistake as M2's hand-packed-`long` dictionary key, just one data structure over. `CalculateConvexHull3D`'s `boundaryFaces.Remove(face)` (upstream: `std::find` + `erase`, itself O(n) in the original too) was ported literally at first; for an input where a large fraction of points end up on the hull (every point already on a sphere surface: 100,000 points, ~12,000 of them hull vertices), that made the loop that retires each examined boundary face roughly quadratic in the number of hull faces, measured at 3.8 seconds. Giving `ConvexHullFace` a second node reference (`BoundaryNode`, separate from the one tracking its membership in the master face list) and removing by that node directly dropped it to 552ms - a ~7x improvement, limited by the genuinely harder output-sensitive cost of a hull with 12,000+ vertices rather than any remaining bookkeeping inefficiency. A more realistic 100,000-point cloud (uniformly distributed, not already convex: 147 hull vertices) completes in ~90ms, inside the design's "100k points under 100ms" target; the fully-convex case is a deliberately adversarial stress test, not the expected shape of M4+'s voxel-patch inputs.
- `dotnet pack` with `EnablePackageValidation` still raises no errors after the M3 additions.
- **A literal transcription of `AABBTree`'s ray/counting formula classifies every interior voxel of every closed mesh as "outside" under `FillMode.Raycast`, for a mesh wound counter-clockwise-from-outside (`TriangleMesh`'s one, documented convention).** `IntersectRayTriTwoSided` returns `sign = d` where `d` is positive when a ray opposes the hit face's true outward normal (an "entering" hit, characteristic of a ray fired from outside toward the mesh) and negative when it aligns with that normal (an "exiting" hit) - and a ray fired from anywhere inside a closed, consistently outward-wound mesh necessarily exits through a face aligned with its own outward normal, on its very first hit, in every direction, with no exception. `Volume.RaycastFill`'s counting `TraceRay` overload treats `faceSign >= 0` as evidence for "inside" and any single `faceSign < 0` hit as immediate, overriding evidence for "outside" (`if (outsideCount) break;`, checked before the inside tally). Combined, every interior point's first ray trips the override and the voxel is marked outside - caught directly: a ray fired from a unit box's dead center outward came back `faceSign < 0`, and before the fix below, `Raycast` left a closed box's entire 50,000-resolution voxel grid with zero interior voxels (measured; `FloodFill` on the same grid gives ~132,000). Fixed by negating only the `sign` this method returns (`sign = -d`); `t`, `u`, `v`, `w` and hit/no-hit are unaffected (verified by running it the other way first - swapping the cross-product order inside the function instead - which also flips `v`/`w` through the shared `1/d` term and broke basic hit detection; that is why the fix is the single final negation, not the cross product). Every literal branch condition elsewhere in `AabbTree.cs` still matches VHACD.h exactly. Full derivation and the fix are in `AabbTree.cs`'s `IntersectRayTriTwoSided`.
  Checked whether upstream's own pipeline might feed the tree oppositely-wound triangles (which would make this a boundary-convention mismatch rather than a bug reachable from a CCW mesh): `VHACDImpl`'s own `m_AABBTree` (~line 7243) is built from `m_indices.emplace_back(i1, i2, i3)` taken directly from the user's `t.mI0/mI1/mI2`, with no winding flip anywhere found. The only two other `faceSign` consumers in VHACD.h (`ShrinkWrap`'s raycast and `VoxelHull::Raycast`, ~lines 5637 and 6378) don't branch on it - the "if the raycast hits a backface, leave the vertex alone" behavior `ShrinkWrap`'s own comment describes is not implemented in this fork's `ShrinkWrap`, which only calls `GetClosestPointWithinDistance`. So `RaycastFill`'s counting overload is the only sign-branching consumer anywhere in this header; there was no independent site to cross-check the fix against.
- A 32-vertex cap on `SphereHighRes` (the full hull: ~65k input vertices, 4186.56 analytic-adjacent volume) keeps **77.7%** of the full hull's volume (24-vertex cap: 74.0%). This matches V-HACD's own queue-ordered (not stack-ordered) boundary-face processing, which its own comment says trades construction speed for a better-shaped reduced hull - `CalculateConvexHull3D` examines `boundaryFaces` from the back and inserts new faces at the front, confirmed to match upstream's `back()` + `push_front`. Not yet compared against native V-HACD's own capped output for the same input, since that needs M5's reference-goldens; if that comparison ever shows a materially different ratio for the same options, the likely place to look is here, not in `Googol`/`AddFace`/`CalculateConvexHull3D`'s core logic (which the determinism and validity tests already exercise hard).
- **`VhacdDecomposer`'s pre-merge output, for a handful of its smallest leaf hulls, legitimately contains a near-zero-area (sometimes exactly zero, by exact double-precision arithmetic) triangle - this is a faithful property of V-HACD's own algorithm, not a HullForge port defect.** Found by a test asserting every output hull passes `ConvexHull.TryValidate` (threshold `1e-20f`): failed on the Sphere fixture (3 of 1228 hulls: 2 `DegenerateFace`, 1 `NotConvex`). All of the bad hulls are tiny, deep leaves of the recursive split (16-20 vertices, volume ~0.0002-0.0005 against a roughly unit-scale input) where ShrinkWrap's projection onto the source mesh lands three hull vertices on three points that are collinear (or extremely nearly so) within the geometry's own floating-point resolution. Settled, not just suspected, by extending `tools/reference-vhacd/main.cpp` with a stderr-only degenerate-face scan (`|cross(b-a,c-a)|^2 < 1e-12` - a looser threshold than `TryValidate`'s, chosen to also catch `NotConvex`-causing slivers like hull 1178's 5.25e-18, which sits between the two thresholds; this is why native's Sphere count is 5 and HullForge's own is 3, not a mismatch - over each native hull's own `m_points`/`m_triangles`, gated behind no flag so it never touches the committed JSON goldens) and running it against the native binary on Sphere: native flags the exact same hull indices with the exact same vertex-index triples HullForge's own diagnostic found (hulls 591/715/1178, tri `(16,1,7)`/`(10,6,3)`/`(10,7,0)`), an index-for-index match. The same native scan against HollowCylinder independently shows the same class of degeneracy (16 of 1401 hulls flagged, e.g. tri `(6,0,1)` on hulls 1357/1384/1397) - this side was only run against native, not cross-checked triple-for-triple against HullForge's own failures there, but it corroborates that this is a property of the algorithm's output in general, not specific to one fixture. Re-running HullForge's own repro (the same 16 points that make up Sphere hull 715, fed straight into `ConvexHullCore.TryCompute` in isolation, both in their natural order and across 2000 random re-orderings) never reproduced the degenerate face - it only appears with the exact vertex order `VoxelHull`'s raw box-hull plus `ShrinkWrap`'s projection actually produce, confirming this is about the specific projected point positions, not an order-dependent robustness gap in `JerezConvexHull`. `VhacdDecomposerTests.Every_output_hull_is_valid_and_statistics_are_self_consistent` now tolerates a small fraction of invalid hulls (`< count/50 + 1`) instead of requiring every hull to pass, with this finding recorded in the test itself; every hull's volume is still asserted positive regardless.
- **CI found two test-only defects M5's local runs never surfaced, both fixed without touching `VhacdDecomposer` itself.** First push to CI after M5 landed: `Cancellation_stops_within_a_reasonable_time_on_a_large_fixture`'s 500ms budget failed on 7 of 9 jobs, up to 2296ms on windows/net481 - measured a full, uncancelled run of the same fixture locally at ~3.9s, confirming cancellation itself was landing correctly and the budget was simply too tight for shared CI runners; raised to 10s (the test's real correctness check is `Assert.ThrowsAsync<OperationCanceledException>`, which a missing checkpoint fails outright regardless of timing - the duration bound only catches a checkpoint so sparse the run stays uninterruptible for seconds). Second push (after that fix): `Overall_progress_never_decreases` failed on ubuntu/net10.0 only, one report of `50.0` appearing after one of `90.0`. Not a `VhacdDecomposer` bug: the test used `System.Progress<T>`, which (absent a captured `SynchronizationContext`, true in a test) posts each `Report()` call to the thread pool rather than invoking it inline - separately-posted callbacks can then run on different pool threads concurrently, reordering them relative to `Decompose`'s own synchronous, single-threaded call sequence. Fixed by replacing it with a trivial synchronous `IProgress<T>` that invokes its callback directly on the calling thread, matching how `Decompose` actually calls it; this also let the `SpinWait`-based "wait for the async callback to catch up" workaround be removed entirely, since there is no longer anything async to wait for. **Lesson for later milestones:** `System.Progress<T>` is the wrong tool for any test asserting an ordering or completeness property across its reports; plain `IProgress<T>` plus a direct callback is both simpler and actually testable.
- **M6's merge phase reproduces native V-HACD's own merged result**, on all four committed fixtures whose unmerged count exceeds the default `MaxHulls` (BoxWithHole 76->64, HollowCylinder 1401->64, Sphere 1228->64, Torus 1561->64) - settled by `MergedGoldenComparisonTests`, not assumed. Hull count matching is structurally guaranteed once the pre-merge count matches (each successful merge reduces it by exactly one), so the real check is total merged volume, summed order-insensitively so the merge queue's own tie-break (`(idA, idB)`, DESIGN.md section 5 rule 2 - a documented, deliberate divergence from `std::priority_queue`'s unspecified ordering among exactly-equal concavities) cannot flake it: 0.0008% for Sphere, 0.037% for BoxWithHole, 0.076% for HollowCylinder, -1.21% for Torus, the test's tolerance pinned at 2% (observed-then-padded, not derived from a spec number - DESIGN.md section 7.3's 0.5-point figure is hull-set-vs-*original-mesh* volume error, a different quantity from this merge-step-vs-native comparison, so it does not govern here). Torus is the only negative delta and far larger than the rest: HullForge's merged set encloses *less* volume than native's there, consistent with a correct cheapest-first greedy picking a cheaper merge order than native's on a rotationally symmetric fixture where many pairs tie (or nearly tie) on concavity - exactly where `Merge.cs`'s own documented tie-break divergence is expected to matter most. Per-hull vertex counts are not compared; which hulls merge among several tied candidates can still differ from native even when total volume matches closely.
- Generating those four merged goldens also answered M5's own open question about itself: native V-HACD's degenerate-face scan (`tools/reference-vhacd/main.cpp`, M5) flags 0 of 64 hulls on every one of the four fixtures post-merge, versus the nonzero fraction already documented pre-merge above (Sphere 5/1228, HollowCylinder 16/1401) - the merge phase does absorb the tiny, near-degenerate leaf hulls that the recursive split alone produces, exactly as guessed, not merely plausibly.
- **M7 hits DESIGN.md's 2x speed-up target on `SphereHighRes` at default options, measured locally (not by the committed test, which uses a cheaper fixture and a loose bound to stay CI-safe - see that test's own comment for why).** Per-stage breakdown at 1 vs. 4 threads: `Voxelizing` ~3.5s both (sequential, not one of the three parallel sites - this alone puts a floor under the overall ratio no matter how well the parallel stages scale), `SplittingHulls` 6.9s -> 2.5s (~2.8x), `MergingHulls` 7.7s -> 2.7s (~2.8x), `FinalizingResults` negligible both. Overall: ~18.7s -> ~9.1s, ~2.06x. Settled by direct measurement during development, not assumed from the per-stage numbers alone; also confirms the two genuinely parallel stages are doing the real work and voxelization is the next thing to look at if a future milestone wants more (M7's own files list does not touch it - DESIGN.md names only the plane-split batch and the two merge-phase loops as parallel sites).
- **`WorkScheduler`'s inline-vs-parallel threshold matters far more than its exact value suggests, because of how `VhacdDecomposer`'s recursive split shapes its own batches.** At the inherited default of 256 (chosen without measurement, by analogy to other magic numbers in the codebase), the overall speed-up above was only ~1.3x: each level of the recursive split has few, large, expensive voxel patches early on and many small, cheap ones later, so a single high threshold inlines exactly the early levels where per-item cost is highest and only parallelizes the late levels where it no longer matters much. Lowering the threshold to 2 (batches of size 1 have nothing to split across workers in any case) took the same fixture from ~1.3x to ~2.06x with no change to correctness (the merged-golden volume deltas are bit-for-bit identical to the pre-threshold-change numbers, confirming the threshold only affects wall time). **Lesson for later milestones:** a "below N items, don't bother parallelizing" threshold is not free to pick by feel when the caller's own batch sizes are correlated with per-item cost, as they are here (and plausibly are for any divide-and-conquer workload); measure against the design's own named benchmark fixture before trusting an assumed constant.

- **`Directory.Build.props`'s global, Release-only `NoWarn` already contains
  CS1591, so a per-project `NoWarn` that *appends* `;CS1591` to remove the
  suppression is a silent no-op** - the project-level value still contains
  CS1591 either way, just via a different route, and a doc build would
  report zero warnings while 65 public members stayed undocumented. Caught
  before writing any doc comments (measured first: `dotnet build -c
  Release` showed 0 warnings with the append form, which should have been
  impossible given how many undocumented members existed). Fixed with
  `$(NoWarn.Replace('CS1591', ''))`, which actually strips the inherited
  token instead of appending a duplicate; the corrected build then showed
  the expected 65 distinct CS1591 warnings (130 lines, once per TFM build
  pass), confirming the gate was real before any doc comments were written
  against it. Anywhere this repo's convention is "parent suppresses,
  child re-enables," `Replace` is required - `NoWarn>$(NoWarn);CODE<` only
  works to *add* a suppression, never to remove one already inherited.
- `AnalysisLevel=latest` resolves per-SDK, not to a fixed ruleset: the CI
  matrix builds Release with SDK 8.0.x, 9.0.x, and 10.0.x, so `latest`
  would mean three different (and, after any future SDK bump, silently
  shifting) sets of default-enabled CA rules under the same
  `TreatWarningsAsErrors=true` - a rule newly defaulted-on in a later SDK
  could turn a clean build red with no code change. Pinned to `8.0` (the
  matrix's oldest SDK) instead, confirmed still zero findings.
- **The LibreMetaverse gap DESIGN.md's Phase 0 research reported (no `HullList`/`Positions`
  writer, no public decomposition hook, `BuildAsset` private) is confirmed against the real
  3.5.2 source, not just the original research pass** - `cinderblocks/libremetaverse` was
  cloned and `Model.cs`/`ModelPhysics.cs`/`MeshFoundry.cs`/`StructuredData.cs`/
  `UtilsConversions.cs` read directly before writing `PhysicsConvexCodec`. Settled the
  implementation-level facts DESIGN.md's table didn't need to state: binary LLSD is
  self-terminating, so `ReplaceInAsset` finds the parts region's start by deserializing the
  header from a `MemoryStream` and reading `stream.Position` afterward (mirrors
  `AssetMesh.Decode`'s own `long start = data.Position;`), rather than needing a separate
  length field; `OSDMap` has plain `IDictionary<string, OSD>` semantics (`ContainsKey`,
  `Keys`, `TryGetValue`, an indexer) plus implicit conversions both ways for `byte[]` and
  `LibreMetaverse.Vector3`, so `PhysicsConvexCodec` never calls `OSD.From*`/`.As*` except
  where a local wants the converted value typed explicitly; `Helpers.ZCompressOSD`/
  `DecompressOSD` and `OSDParser.Serialize/DeserializeLLSDBinary` (all in `LibreMetaverse.Assets`,
  already a dependency) are reused directly - `PhysicsConvexCodec` has no zlib or binary-LLSD
  framing code of its own. `LibreMetaverse.Vector3`/`Utils`/`Helpers` all live in the
  namespace `LibreMetaverse` (not `.Types`, despite `Vector3`/`Utils` shipping in the
  `LibreMetaverse.Types` package) - colliding with `System.Numerics.Vector3`, worked around
  with file-scoped `using LmvVector3 = LibreMetaverse.Vector3;` aliases rather than a plain
  `using LibreMetaverse;`, which would make every bare `Vector3` in the file ambiguous.
  `LibreMetaverse.Rendering.MeshFoundry.MeshSubMeshAsConvexHulls`'s `Primitive` parameter is
  confirmed dead code for this purpose (unused inside the method), so the cross-check test
  passes a bare `new Primitive()` with no effect on the result. The quantization formula
  (`Utils.FloatToUInt16`/`UInt16ToFloat`) and the asymmetric zero-snap on decode only (DESIGN.md
  section 1.1) are both confirmed byte-for-byte from source, and `PhysicsConvexCodecTests`'s
  own cross-check against a live `MeshFoundry` instance (not just against hand-derived
  expected bytes) passes with a two-quantum tolerance that absorbs exactly that asymmetry.

- **Abs'ing only the final numerator-minus-denominator difference is not the same fix as abs'ing
  the mesh volume before comparing, and the two differ by 400 percentage points on a real
  input, not just in theory.** `VolumeErrorPercent`'s formula needs `meshVolume`'s *magnitude*
  compared against `hullVolumeTotal` (itself already unsigned): on the CLI's inverted-winding
  box (hull volume +8, signed mesh volume -8), the correct computation is
  `|8 - |-8|| / |-8| * 100 = 0%`. An advisor review caught that the fix drafted first -
  `Math.Abs(hullVolumeTotal - meshVolume) / Math.Abs(meshVolume) * 100` - still subtracts the
  positive hull volume from the *signed* (negative) mesh volume before taking any absolute
  value, giving `|8 - (-8)| / 8 * 100 = 200%`: a different wrong answer (the original bug gave
  -200%), not a corrected one. A regression test asserting only "non-negative" passed against
  both the bug and this near-miss, which is why the real test compares the statistic across a
  mesh and its winding-inverted twin for equality, not just a sign check. Caught before commit,
  not after.

- **`VolumeErrorPercent` can legitimately read tens of percent for an already-convex input at
  default `Resolution`, and the variation is non-monotonic in the input's own shape - neither a
  bug nor anything M10's sign-bug fix missed.** Found writing M11's new decomposer property test,
  which originally assumed a convex polytope should decompose with error near zero: direct
  measurement on a family of boxes at identical `Resolution=400,000` gave half-extents (1,1,1) ->
  0.00%, (1,1,10) -> 0.00%, but (1,1,3), in between those two, -> 7.20%, with only one hull
  output each time (no splitting happened in any of the three - the decomposer's own per-patch
  completion test, `VoxelHull.IsComplete`, was satisfied immediately in every case). The two
  statistics are genuinely different quantities: `IsComplete`'s `VolumeError` compares a voxel
  patch's own convex-hull volume against its literal filled-voxel-cube volume (a proxy for "is
  this patch's boundary already smooth"), while `DecompositionStatistics.VolumeErrorPercent`
  compares the final output hull's volume against the *original continuous mesh's* volume - the
  gap between the two is pure voxelize/shrink-wrap/rescale quantization, present even with zero
  splitting, and which grid dimensions happen to land well or badly for a given box's exact
  proportions is not a smooth function of aspect ratio.

  A separate, sharper case surfaced by the same property test - a random 8-vertex convex
  polytope (a skewed, octahedron-like hull, `TryValidate` confirmed `True`) whose
  `hullCountBeforeMerge` stayed at 1420-1521 from `Resolution=400,000` all the way to 16,000,000,
  with `VolumeErrorPercent` only falling from 16.28% to 5.33% over that same 40x resolution
  increase - looked enough like a real defect (a genuinely convex input should not need 1400+
  hulls, and should converge quickly with resolution if it is just quantization) that it was
  checked against ground truth rather than assumed benign: the exact vertex set was written to
  an OBJ and run through `tools/reference-vhacd` at the same options
  (`-r 400000 -m 256`). Native V-HACD's own always-unmerged baseline pass reports
  `"hullCountBeforeMerge": 1420` - an exact match to HullForge's figure, not merely a similar
  one. This settles that specific case as a faithfully-reproduced property of the real
  algorithm, not a port defect: V-HACD's per-patch concavity metric (hull-of-voxel-corners
  volume vs. literal voxel-cube volume) can stay "unconvinced" a sharply-faceted but genuinely
  convex shape is done splitting for a very long time, independent of which implementation runs
  it. A second, broader investigation (random "blobby" - bounded-aspect-ratio, not needle-thin -
  convex polytopes, and random unions of 1-4 boxes) measured maxima of 25.87% and 53.37%
  respectively over 150 trials each, the latter mostly from cases where independently placed
  boxes create real, substantial concavity (near-touching corners, overlap slivers), not
  quantization at all - this broader claim rests on the same mechanism just confirmed, plus
  M6's existing native cross-check of the merged case on curated fixtures, but was not itself
  re-run against native for every trial, so treat "this generalizes" as well-supported, not
  independently re-verified at the same strength as the 1420 figure above.

  **Practical consequence for any future claim about accuracy**: "volume error" in this codebase
  is a real, useful diagnostic, but is not a tight bound on fidelity for arbitrary input at
  default options - a caller who needs a specific accuracy guarantee should measure on their
  own representative geometry, not assume the low percentages the curated test fixtures show are
  typical. `VhacdDecomposerPropertyTests`' own tolerances (50%/90%) and doc comment record this
  in full; nothing was changed in `VhacdDecomposer`, `VoxelHull`, or the statistics formula
  itself as a result, since there is no single-formula fix for "voxelization has finite
  resolution."

## Assumed (not yet verified)

- The simulator rejects or truncates more than 256 hulls (wiki statement only).
- Havok parameter ranges beyond what the floater code shows (Retain% 0..1 by 0.01, Cosine% 0.9..1 by 0.001) and the Detail Scale range 0.0..0.3 from the wiki.
- A V-HACD port with the determinism rules in DESIGN.md section 5 reproduces native hull counts exactly; coordinate equality may differ at the last bits. M6 verified the *merged* count on the four fixtures where merging actually runs at the default cap (see Verified above); pre-merge counts were already verified in M5 on all ten. Exact post-merge coordinate/vertex-count equality is still not asserted, for the tie-break reason given there.
- The owner accepts a LibreMetaverse pull request (DESIGN.md 2.4 route 1).
- `PointCloudAnalysis`'s closed-form eigenvalue solver is correct for the cases exercised by the current tests: coincident/collinear/coplanar/genuine-volume point sets, a thin-but-solid plate (rank 3, not 2 - the case where an over-eager near-zero threshold would misreport), and a flat square rotated off every coordinate axis (still rank 2, not accidentally rank 3 from the rotation). It has not yet been stress-tested against pathological near-degenerate covariance matrices beyond these cases.
- `Googol`'s exact-arithmetic fallback is correct for the cases `GoogolTests` exercises directly (round-trip conversion across a wide range of magnitudes including subnormals, and `+`/`-`/`*` agreement with `double` arithmetic on well-conditioned inputs) and is implicitly exercised by the 10,000-trial random-point-cloud property test (which would surface a wrong orientation sign as a `TryValidate` failure, same as the orphan-vertex bug it already caught once). It has not been tested against a hand-constructed input engineered to land exactly on the `ConvexHullFace.Evaluate` fallback boundary (where the fast double determinant's own error bound is inconclusive) - worth one if a future milestone's reference-parity testing ever turns up a sign disagreement traceable there.
- The box-inflate epsilon in `JerezConvexHull.BuildTreeRecurse` is matched to upstream's reduced-precision float literal on purpose (see the file), but no other float-vs-double literal mismatches between this port and the C++ source have been specifically hunted for; none are known to matter for M3's acceptance bar, which does not require byte-parity with native V-HACD.
- That native V-HACD's own `Raycast` fill mode behaves the same way HullForge's now does on a counter-clockwise-wound mesh (full interior fill, matching `FloodFill` closely on a closed mesh) is **not yet checked against the native binary**, only derived from first principles and confirmed self-consistent (see the sign-bug entry above). Tried settling this empirically with the scratch `v-hacd/app/TestVHACD.exe` on a hand-built, verified-CCW unit cube OBJ (`-f flood` vs `-f raycast`): both produced 1 convex hull, which is not a discriminating test - a cube's hull is identical whether built from only its surface voxels or a fully-filled grid, so this didn't resolve the question either way. **If M5's or M6's reference-goldens disagree with HullForge specifically on `FillMode.Raycast` results (and only that mode), this sign fix is the first place to look** - re-run the comparison against a non-convex fixture (something with a real concave pocket, where surface-only vs. fully-filled voxels produce different downstream hull counts) before assuming the fix itself is wrong.

## Open problems

- None blocking. Of the six questions in DESIGN.md section 12: Havok-style
  presets and netstandard2.0 were settled in M1/M2. Reference goldens
  (question 5) are settled as of M5: the owner chose "build locally now"
  (`tools/reference-vhacd`, built once by hand against a vendored
  `VHACD.h`, goldens committed as JSON under `tests/HullForge.Reference`)
  over a CI-built-on-demand job. Test models (question 6) are settled as
  implemented: generated fixtures only, per DESIGN's own recommendation -
  no CC0 model files were added. Package names (1) remains open but is not
  needed before release (M12). The LibreMetaverse PR route (2) is drafted
  as of M9 (`docs/LMV-PR.md`) but not submitted or approved by the owner;
  route 2 of 2.4 (`PhysicsConvexCodec.ReplaceInAsset`) ships regardless and
  does not depend on the answer.
- `HullForge.Cli` has a test project as of M11 (`HullForge.Cli.Tests`), but it holds exactly one
  test - the corrupt-OBJ fuzz loop DESIGN.md's M11 goal asks for. `CliOptions`/`ModelMeshLoader`/
  `HullOutputWriter`/`PhysicsConvexWriter` still have no unit tests of their own; they are
  verified only by the extensive manual runs M10 did (`--help`, every flag combination, `--sl`
  with independent LibreMetaverse-decoder cross-check, glTF node-transform combining,
  determinism via byte comparison, every error exit path) plus the CI smoke test. Not blocking
  any milestone's acceptance bar so far; worth a look if a future milestone has spare time.

## Exact next step

Start M12 (Release 0.1.0) in a fresh session, per DESIGN.md section 10: a `CHANGELOG.md` entry
(still at its M1 skeleton - 0.1.0 Unreleased, no real entries written yet), a final README pass,
package READMEs (the root `README.md` is packed into every project per `Directory.Build.props`
when a project has none of its own - confirm that is still the intended story, or give
`HullForge.Cli`/`HullForge.LibreMetaverse` their own), `docs/RELEASING.md` with the trusted-
publishing policy instructions, a dry run of the tag workflow via `workflow_dispatch`, then the
owner pushes `v0.1.0`. Acceptance per DESIGN.md: packages produced by CI install into a fresh
console app on net8.0 and net481 and decompose a cube.

One carry-over from M7, still not picked up by M10 or M11: DESIGN.md section 10's M7 acceptance
asks for "cross-OS hashes committed and checked in CI" (not built - see the M7 Done entry for
what exists instead) and for byte-identical results "for every fixture and option set" under
parallelism (still only checked directly for one fixture/option combination, plus incidental
coverage elsewhere - see the note below the M7 entry). Not blocking M12; a release doesn't need
it, but it would be a reasonable thing to fold into a post-0.1.0 maintenance pass. Out of scope
per DESIGN.md: Radegast (M13).

## Scratch references (not committed)

Clones used for research live in the session scratchpad only:
secondlife/viewer (sparse), cinderblocks/libremetaverse, ZlibCore, radegast,
kmammou/v-hacd, SarahWeiii/CoACD, HiceS/SharpMesh, DesignEngrLab/MIConvexHull,
FirestormViewer/3p-ndPhysicsStub, Nicky-D/ndMeshDecomposing, Firestorm's
`llphysicsextensionsos` files. Re-clone as needed; nothing from the LGPL
sources may be copied into this repository.
