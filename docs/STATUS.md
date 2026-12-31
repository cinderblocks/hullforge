# HullForge status

Last updated: 2026-12-30 (M3 complete).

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
- `System.Index`/`Range` (`arr[^1]`) requires the real `System.Index` type and does **not** fall back to a compiler-synthesized pattern on net481 even for a type with `Count`+indexer (`List<T>`); confirmed by a build error, not assumption. Avoid `^`/`..` anywhere a file might ever need to compile for net481; use `list[list.Count - 1]` etc.
- `dotnet pack` with `EnablePackageValidation` raises no errors for the current public API across all targeted TFMs.
- GitHub Actions CI (`.github/workflows/ci.yml`) ran successfully on the first real push: all 9 OS/SDK test jobs green including the net481-on-Windows step, Pack succeeded, Publish correctly skipped (push, not a tag).
- **A point the incremental hull builder accepts can later be enclosed by points added after it, and upstream's own `QuickHull::ComputeConvexHull` does not account for this**: `ConvexHull::GetVertexPool()` only ever grows, so a vertex that stops being referenced by any face (because every face touching it got replaced during a later point's insertion) stays in the array upstream copies into its output `m_vertices` regardless. Found via a 10,000-trial CsCheck property test failing `TryValidate` with `NotConvex` on an input whose hull should have passed; traced by hand-checking the Euler characteristic (V=8, F=10 - no closed triangulated 2-manifold can have that combination, since F must equal 2V-4) and then finding one vertex index absent from every face. HullForge's public `ConvexHull.Compute` now compacts the pool to only the vertices `Faces` still references and remaps indices before returning, so this is invisible to callers; documented in `ConvexHull.cs` rather than changed in the ported `JerezConvexHull` itself, since the pool's extra entries are harmless there (nothing re-reads `VertexPool` by index after the fact) and this keeps the port faithful to upstream's own field, just not to its facade's blind copy.
- **Removing "the element whose reference you are already holding" from a `LinkedList<T>` by value, not by node, is an O(n) linear scan, not O(1)** - the same shape of mistake as M2's hand-packed-`long` dictionary key, just one data structure over. `CalculateConvexHull3D`'s `boundaryFaces.Remove(face)` (upstream: `std::find` + `erase`, itself O(n) in the original too) was ported literally at first; for an input where a large fraction of points end up on the hull (every point already on a sphere surface: 100,000 points, ~12,000 of them hull vertices), that made the loop that retires each examined boundary face roughly quadratic in the number of hull faces, measured at 3.8 seconds. Giving `ConvexHullFace` a second node reference (`BoundaryNode`, separate from the one tracking its membership in the master face list) and removing by that node directly dropped it to 552ms - a ~7x improvement, limited by the genuinely harder output-sensitive cost of a hull with 12,000+ vertices rather than any remaining bookkeeping inefficiency. A more realistic 100,000-point cloud (uniformly distributed, not already convex: 147 hull vertices) completes in ~90ms, inside the design's "100k points under 100ms" target; the fully-convex case is a deliberately adversarial stress test, not the expected shape of M4+'s voxel-patch inputs.
- `dotnet pack` with `EnablePackageValidation` still raises no errors after the M3 additions.
- A 32-vertex cap on `SphereHighRes` (the full hull: ~65k input vertices, 4186.56 analytic-adjacent volume) keeps **77.7%** of the full hull's volume (24-vertex cap: 74.0%). This matches V-HACD's own queue-ordered (not stack-ordered) boundary-face processing, which its own comment says trades construction speed for a better-shaped reduced hull - `CalculateConvexHull3D` examines `boundaryFaces` from the back and inserts new faces at the front, confirmed to match upstream's `back()` + `push_front`. Not yet compared against native V-HACD's own capped output for the same input, since that needs M5's reference-goldens; if that comparison ever shows a materially different ratio for the same options, the likely place to look is here, not in `Googol`/`AddFace`/`CalculateConvexHull3D`'s core logic (which the determinism and validity tests already exercise hard).

## Assumed (not yet verified)

- The simulator rejects or truncates more than 256 hulls (wiki statement only).
- Havok parameter ranges beyond what the floater code shows (Retain% 0..1 by 0.01, Cosine% 0.9..1 by 0.001) and the Detail Scale range 0.0..0.3 from the wiki.
- A V-HACD port with the determinism rules in DESIGN.md section 5 reproduces native hull counts exactly; coordinate equality may differ at the last bits.
- The owner accepts a LibreMetaverse pull request (DESIGN.md 2.4 route 1).
- `PointCloudAnalysis`'s closed-form eigenvalue solver is correct for the cases exercised by the current tests: coincident/collinear/coplanar/genuine-volume point sets, a thin-but-solid plate (rank 3, not 2 - the case where an over-eager near-zero threshold would misreport), and a flat square rotated off every coordinate axis (still rank 2, not accidentally rank 3 from the rotation). It has not yet been stress-tested against pathological near-degenerate covariance matrices beyond these cases.
- `Googol`'s exact-arithmetic fallback is correct for the cases `GoogolTests` exercises directly (round-trip conversion across a wide range of magnitudes including subnormals, and `+`/`-`/`*` agreement with `double` arithmetic on well-conditioned inputs) and is implicitly exercised by the 10,000-trial random-point-cloud property test (which would surface a wrong orientation sign as a `TryValidate` failure, same as the orphan-vertex bug it already caught once). It has not been tested against a hand-constructed input engineered to land exactly on the `ConvexHullFace.Evaluate` fallback boundary (where the fast double determinant's own error bound is inconclusive) - worth one if a future milestone's reference-parity testing ever turns up a sign disagreement traceable there.
- The box-inflate epsilon in `JerezConvexHull.BuildTreeRecurse` is matched to upstream's reduced-precision float literal on purpose (see the file), but no other float-vs-double literal mismatches between this port and the C++ source have been specifically hunted for; none are known to matter for M3's acceptance bar, which does not require byte-parity with native V-HACD.

## Open problems

- None blocking. The six questions in DESIGN.md section 12 still need the
  owner's answers for the items not already settled in M1/M2 (Havok-style
  presets and netstandard2.0 are settled; reference-goldens and
  test-model sourcing remain open and are only needed starting M5).

## Exact next step

Start M4 (voxelizer and AABB tree, medium, strong if time allows) in a
fresh session: port `AABBTree` (build, ray trace, closest point),
`Volume` (voxelize, flood fill, raycast fill, surface only), and
`VertexIndex`/`KdTree` (vertex welding) from V-HACD 4.1, per DESIGN.md
section 10's M4 entry. Watch for the same two traps M2 and M3 already
hit once each: a hand-packed integer key into any `Dictionary`/`HashSet`
(use a `ValueTuple` or `HashCode.Combine`), and removing an item you
already hold a reference to from a `List`/`LinkedList` by value instead
of by index/node. `Vec3d` (M2) and the AABB-tree node pattern already
used in `JerezConvexHull` (plain GC references, no pool) are both
reusable here rather than being reinvented.

## Scratch references (not committed)

Clones used for research live in the session scratchpad only:
secondlife/viewer (sparse), cinderblocks/libremetaverse, ZlibCore, radegast,
kmammou/v-hacd, SarahWeiii/CoACD, HiceS/SharpMesh, DesignEngrLab/MIConvexHull,
FirestormViewer/3p-ndPhysicsStub, Nicky-D/ndMeshDecomposing, Firestorm's
`llphysicsextensionsos` files. Re-clone as needed; nothing from the LGPL
sources may be copied into this repository.
