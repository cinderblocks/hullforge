# HullForge status

Last updated: 2026-12-30 (M1 complete).

A new session should read `docs/DESIGN.md` first, then this file, and work
on exactly one milestone from DESIGN.md section 10.

## Done

- Phase 0 research and `docs/DESIGN.md`, `docs/STATUS.md`,
  `docs/ADITI-CHECKLIST.md` (see prior entries below).
- M1 (repository skeleton): solution and five projects build and test
  clean on net481, net8.0, net9.0, net10.0, netstandard2.0 and
  netstandard2.1 as applicable; `dotnet pack` produces three valid
  packages (`HullForge`, `HullForge.LibreMetaverse`, `HullForge.Cli`)
  with icon, README, license and symbol packages; `EnablePackageValidation`
  passes. CI workflow written (unrun; no remote yet).
- Package 2 renamed from the design's working name `HullForge.SecondLife`
  to `HullForge.LibreMetaverse`: "SecondLife" in a published package id
  risks Linden Lab's trademark, and the `physics_convex` format and limits
  are identical on OpenSimulator, so naming the package for the library it
  extends fits better than naming it for one grid. The internal
  `SecondLifeLimits` type became `MeshPhysicsLimits` for the same reason.
  DESIGN.md and this file reflect the new name throughout; the Second Life
  / OpenSimulator *behavior* documentation (section 4, the wiki research
  in section 1) is unchanged, only the package/namespace identifier moved.

## Verified (read from source or fetched on 2026-12-30)

- Quantization formula and block layout: `llmodel.cpp` `Decomposition::asLLSD`/`fromLLSD`.
- `HullList` 0 = 256; single `Min`/`Max` domain for base hull and hulls together.
- Base hull during upload is `buildSingleHull` on the physics model, else low, medium, high LOD; box fallback.
- Upload sets `physics_shape_type` 0 (PRIM) when a physics model exists, else 2.
- Official open-source viewer and Firestorm use V-HACD 4.1 with parameters Fill Mode, Voxel Resolution (200k..2M), Num Hulls (1..256, default 8), Num Vertices (3..256, default 32), Error Tolerance (default 1).
- LibreMetaverse writes only `BoundingVerts` (no `HullList`), always sends `physics_shape_type` 2, has no public hook for a decomposition.
- NuGet: `HullForge`, `HullForge.LibreMetaverse`, `HullForge.Cli` free; `Concavity`, `VHACD.Net` taken.
- Local SDKs: 8.0.428 and 11.0.101; `global.json` (`"version": "8.0"`, `rollForward: latestMajor`) resolves to 11.0.101, which opens the `.slnx` format fine.
- A shared `OutputPath` across projects (the LibreMetaverse convention) is unsafe when two assembly names differ only by case: `HullForge` (core) and the CLI's original `hullforge` AssemblyName collided on Windows' case-insensitive filesystem in `bin/net8.0/`, corrupting whichever built second and causing `TypeLoadException` in the other project's tests. Fixed by giving the CLI project `AssemblyName=HullForge.Cli` and keeping `ToolCommandName=hullforge` separate (the tool's installed command name doesn't need to match its assembly name). Any future project in this repo must avoid an assembly name that's a case-only variant of an existing one.
- `dotnet pack` with `EnablePackageValidation` raises no errors for the current (stub) public API across all targeted TFMs.

## Assumed (not yet verified)

- The simulator rejects or truncates more than 256 hulls (wiki statement only).
- Havok parameter ranges beyond what the floater code shows (Retain% 0..1 by 0.01, Cosine% 0.9..1 by 0.001) and the Detail Scale range 0.0..0.3 from the wiki.
- A V-HACD port with the determinism rules in DESIGN.md section 5 reproduces native hull counts exactly; coordinate equality may differ at the last bits.
- The owner accepts a LibreMetaverse pull request (DESIGN.md 2.4 route 1).
- The CI workflow in `.github/workflows/ci.yml` is syntactically valid (checked with a local YAML parser) but has never run on GitHub Actions; there is no remote yet. It triggers on pushes to `master` (this repo's current branch, and the convention in the owner's other repos) and runs net481 tests on the Windows runner, the only place that TFM can execute.

## Open problems

- None blocking. The six questions in DESIGN.md section 12 still need the
  owner's answers for the items M1 didn't force a choice on (Havok-style
  presets were implemented in `AnalyzeOptions.FromHavokStyle`, so that one
  is effectively settled; netstandard2.0 is in place; reference-goldens
  and test-model sourcing remain open and are only needed starting M5).

## Exact next step

Start M2 (geometry foundations and fixtures) in a fresh session:
implement `MeshValidator.Validate`/`Repair` in `src/HullForge/Geometry/`
and the fixture generators in `tests/HullForge.Tests/Fixtures/` per
DESIGN.md section 10, M2. `ConvexHull.Compute`/`TryValidate` and the
V-HACD port itself stay stubs until M3 onward.

## Scratch references (not committed)

Clones used for research live in the session scratchpad only:
secondlife/viewer (sparse), cinderblocks/libremetaverse, ZlibCore, radegast,
kmammou/v-hacd, SarahWeiii/CoACD, HiceS/SharpMesh, DesignEngrLab/MIConvexHull,
FirestormViewer/3p-ndPhysicsStub, Nicky-D/ndMeshDecomposing, Firestorm's
`llphysicsextensionsos` files. Re-clone as needed; nothing from the LGPL
sources may be copied into this repository.
