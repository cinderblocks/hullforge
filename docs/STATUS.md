# HullForge status

Last updated: 2026-12-30 (M2 complete).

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

## Assumed (not yet verified)

- The simulator rejects or truncates more than 256 hulls (wiki statement only).
- Havok parameter ranges beyond what the floater code shows (Retain% 0..1 by 0.01, Cosine% 0.9..1 by 0.001) and the Detail Scale range 0.0..0.3 from the wiki.
- A V-HACD port with the determinism rules in DESIGN.md section 5 reproduces native hull counts exactly; coordinate equality may differ at the last bits.
- The owner accepts a LibreMetaverse pull request (DESIGN.md 2.4 route 1).
- `PointCloudAnalysis`'s closed-form eigenvalue solver is correct for the cases exercised by the current tests: coincident/collinear/coplanar/genuine-volume point sets, a thin-but-solid plate (rank 3, not 2 - the case where an over-eager near-zero threshold would misreport), and a flat square rotated off every coordinate axis (still rank 2, not accidentally rank 3 from the rotation). It has not yet been stress-tested against pathological near-degenerate covariance matrices beyond these cases. Worth a dedicated property test when M3 (convex hull) starts relying on it too.

## Open problems

- None blocking. The six questions in DESIGN.md section 12 still need the
  owner's answers for the items not already settled in M1/M2 (Havok-style
  presets and netstandard2.0 are settled; reference-goldens and
  test-model sourcing remain open and are only needed starting M5).

## Exact next step

Start M3 (convex hull, strong model) in a fresh session: port `Googol`,
the Jerez `ConvexHull` builder, `ndNormalMap`, and the `QuickHull` facade
from V-HACD 4.1 (BSD-3-Clause; copy the upstream notice into the new
files' headers, matching `THIRD-PARTY-NOTICES.md`), then implement
`HullForge.ConvexHull.Compute`/`TryValidate` on top. `PointCloudAnalysis`
from M2 is already available for degenerate-input detection; reuse it
rather than writing a second coplanarity check.

## Scratch references (not committed)

Clones used for research live in the session scratchpad only:
secondlife/viewer (sparse), cinderblocks/libremetaverse, ZlibCore, radegast,
kmammou/v-hacd, SarahWeiii/CoACD, HiceS/SharpMesh, DesignEngrLab/MIConvexHull,
FirestormViewer/3p-ndPhysicsStub, Nicky-D/ndMeshDecomposing, Firestorm's
`llphysicsextensionsos` files. Re-clone as needed; nothing from the LGPL
sources may be copied into this repository.
