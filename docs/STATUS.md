# HullForge status

Last updated: 2026-12-30 (Phase 0).

A new session should read `docs/DESIGN.md` first, then this file, and work
on exactly one milestone from DESIGN.md section 10.

## Done

- Phase 0 research: Second Life asset format and `physics_convex` encoding
  (from viewer source), viewer decomposition pipeline (Havok and the new
  open-source V-HACD back end), LibreMetaverse's current mesh and physics
  code, V-HACD 4.1 internals, CoACD, MIConvexHull, SharpMesh, existing
  NuGet packages, NuGet ID availability, the owner's repo conventions.
- `docs/DESIGN.md` written: findings, architecture, public API, Second Life
  behaviour mapping, determinism rules, validation behaviour, testing
  strategy, packaging and CI plan, licenses, milestones M1 to M13, open
  questions.
- `docs/ADITI-CHECKLIST.md` written (manual beta-grid test checklist).

## Verified (read from source or fetched on 2026-12-30)

- Quantization formula and block layout: `llmodel.cpp` `Decomposition::asLLSD`/`fromLLSD`.
- `HullList` 0 = 256; single `Min`/`Max` domain for base hull and hulls together.
- Base hull during upload is `buildSingleHull` on the physics model, else low, medium, high LOD; box fallback.
- Upload sets `physics_shape_type` 0 (PRIM) when a physics model exists, else 2.
- Official open-source viewer and Firestorm use V-HACD 4.1 with parameters Fill Mode, Voxel Resolution (200k..2M), Num Hulls (1..256, default 8), Num Vertices (3..256, default 32), Error Tolerance (default 1).
- LibreMetaverse writes only `BoundingVerts` (no `HullList`), always sends `physics_shape_type` 2, has no public hook for a decomposition.
- NuGet: `HullForge`, `HullForge.LibreMetaverse`, `HullForge.Cli` free; `Concavity`, `VHACD.Net` taken.
- Local SDKs: 8.0.428 and 11.0.101.

## Assumed (not yet verified)

- The simulator rejects or truncates more than 256 hulls (wiki statement only).
- Havok parameter ranges beyond what the floater code shows (Retain% 0..1 by 0.01, Cosine% 0.9..1 by 0.001) and the Detail Scale range 0.0..0.3 from the wiki.
- A V-HACD port with the determinism rules in DESIGN.md section 5 reproduces native hull counts exactly; coordinate equality may differ at the last bits.
- The owner accepts a LibreMetaverse pull request (DESIGN.md 2.4 route 1).

## Open problems

- None blocking. The six questions in DESIGN.md section 12 need the owner's answers; defaults are recommended in each.

## Exact next step

Wait for the owner's approval of `docs/DESIGN.md`. Then start M1
(repository skeleton) in a fresh session: create the solution layout from
DESIGN.md 2.6, the public type stubs from section 3, CI from section 8, and
update this file.

## Scratch references (not committed)

Clones used for research live in the session scratchpad only:
secondlife/viewer (sparse), cinderblocks/libremetaverse, ZlibCore, radegast,
kmammou/v-hacd, SarahWeiii/CoACD, HiceS/SharpMesh, DesignEngrLab/MIConvexHull,
FirestormViewer/3p-ndPhysicsStub, Nicky-D/ndMeshDecomposing, Firestorm's
`llphysicsextensionsos` files. Re-clone as needed; nothing from the LGPL
sources may be copied into this repository.
