# HullForge design

Status: approved. Written 2026-12-30 against the sources listed in
section 1.5. See `docs/STATUS.md` for current progress against the
milestone plan in section 10.

HullForge is a pure managed C# library that does approximate convex
decomposition of triangle meshes. Its first consumers are LibreMetaverse and
Radegast, which need the physics shapes the Second Life mesh uploader
produces, but the core package knows nothing about Second Life.

Sections:

1. Research findings
2. Architecture
3. Public API
4. Second Life behaviour: what is matched, approximated, or not offered
5. Determinism, threading, cancellation
6. Mesh validation and repair
7. Testing strategy
8. Packaging, repository layout, CI
9. Licenses and third-party notices
10. Milestone plan
11. Radegast (placeholder; proposal comes after the libraries work)
12. Open questions for the owner

---

## 1. Research findings

Everything below was read from source or fetched on 2026-12-30. Items the
owner's brief listed as leads are marked **confirmed**, **corrected** or
**unverified**.

### 1.1 The Second Life mesh asset and the `physics_convex` block

Source of truth: `indra/llprimitive/llmodel.cpp` in secondlife/viewer
(commit c52f3f0, 2026-12-29), functions `LLModel::Decomposition::asLLSD`
and `fromLLSD`, plus `LLModel::writeModel`. The wiki page
Mesh/Mesh_Asset_Format agrees but omits the formula.

The asset is a binary LLSD header followed by concatenated parts. Each part
is binary LLSD, zlib-compressed (zlib framing, not gzip, despite the wiki's
wording; LibreMetaverse uses ZlibCore `ZOutputStream` to write and strips
the framing to inflate). The header names each part with `offset` (from the
end of the header) and `size`.

`physics_convex` is a map:

| Key | Type | Meaning |
|---|---|---|
| `Min`, `Max` | LLSD arrays of 3 reals | Quantization domain. Written by the viewer every time. Decoder falls back to -0.5..0.5 only when absent. |
| `BoundingVerts` | binary | Base hull: N points, each 3 little-endian U16. No count field; N = bytes / 6. |
| `HullList` | binary | One U8 per hull: number of points in that hull. **0 means 256.** Optional. |
| `Positions` | binary | Points of all hulls, in `HullList` order, 3 little-endian U16 each. Present iff `HullList` is. |

**Quantization (confirmed from viewer code; the wiki has no formula):**

```
encode: u16 = (U16)( ((v - min) / (max - min)) * 65535 )      // truncation, not rounding
decode: v   = u16 / 65535 * (max - min) + min
```

One `Min`/`Max` covers the base hull and every decomposed hull together
(the viewer computes it over all of them). The viewer does not guard a zero
range on an axis: a flat hull divides by zero. HullForge must expand a
degenerate axis before encoding (LibreMetaverse currently refuses to write
such a hull and falls back to a box).

LibreMetaverse's encoder helper `Utils.FloatToUInt16` is the same
truncating formula. Its decoder `Utils.UInt16ToFloat` snaps values within
one quantum of zero to exactly zero, which the viewer does not do; the
difference is below one quantum and only matters for byte-exact round-trip
tests (compare in quantized space, not float space).

Constraints found in the viewer:

- Each decomposed hull must have at least 3 unique quantized points on
  write (asserted) and the decoder expects at least 4 unique points
  (assertion present but commented out). HullForge will require 4
  non-coplanar points per hull.
- `HullList` is a byte per hull, so 256 points per hull is the hard
  encoding limit. The viewer warns when a hull exceeds 256 points
  (`phys_status_vertex_limit_exceeded`). The viewer writes `(U8)size`, so
  256 wraps to 0 naturally.
- 256 hulls maximum is stated by the wiki and enforced by the open-source
  viewer UI (spinner limit). **Unverified** whether the simulator rejects
  more; the Aditi checklist tests it.
- When a decomposition (`HullList`) is present, `writeModel` drops the
  `physics_mesh` part. The two are mutually exclusive in an asset.
- Upload payload: `instance_list[i].physics_shape_type` is `PRIM` (0) when
  the instance has a physics model or decomposition, else `CONVEX_HULL`
  (2). LibreMetaverse currently always sends 2, so a decomposition it
  uploaded would be ignored by the object until the shape type is changed
  in-world. The adapter must set 0 when hulls are present.
- Multi-object uploads: one `physics_convex` block per mesh asset in
  `mesh_list`, as the owner expected. **Confirmed.**
- Submodels (a model split because it had more than 8 materials) get a
  fake empty decomposition and `physics_shape_type` NONE.

**Base hull during upload (confirmed):** `LLMeshUploadThread` queues a
`single_hull` request per model using the physics model if supplied, else
the low LOD, else medium, else high. It calls `setMeshData(vertex_based =
true)` then `buildSingleHull()`. If that fails it writes an 8-corner
axis-aligned box. The wiki's description ("Preview mode, then Simplify with
Retain% = 0") describes what the Havok library does inside
`buildSingleHull`; the open-source replacement (next section) does a plain
quickhull capped at 256 vertices.

**Degenerate triangle filter (confirmed, `LLPhysicsDecomp::Request`):**
positions per request are capped at 65535 (faces beyond that are skipped),
and a triangle is kept only if `|a|²|b|² - (a·b)² > t` with
`t = min(0.0002, shortest_bbox_side * 0.000002)`. That quantity is four
times the squared area.

### 1.2 How the viewer drives decomposition

`LLConvexDecomposition` is an abstract interface (header is LGPL, read
only). The UI is data-driven: `getStages()` returns named stages,
`getParameters()` returns named, typed parameters bound to a stage, and the
floater builds controls from them. Flow per model: `genDecomposition`,
`bindDecomposition`, `setMeshData` (only for stage 0), `setParam` for every
parameter, `executeStage(stage)`, then `getHullFromStage` and
`getMeshFromStage` for each hull. Stage 1 operates on stage 0's results
without new mesh data. A callback receives progress and may cancel.

**Correction to the brief: there are now two decomposition back ends in the
official open-source tree.**

1. **Havok** (proprietary, `LL_HAVOK` builds, what Linden Lab ships).
   Parameter table is not in open source. Names recovered from the floater
   XML and C++: stage "Decompose" (button labelled Analyze) with `Method`
   (enum Surface / Solid / Wrap), `Decompose Quality` (enum Preview / High),
   `Cosine%` (float 0.9..1.0 step 0.001, shown as a 10-entry Smooth combo),
   `Close Holes (Slow)` (bool); stage "Simplify" with `Simplify Method`
   (enum Retain% / Detail / Better Detail), `Combine Quality` (int, shown as
   "Passes", default 1), `Detail Scale` (float; wiki says 0.0 to 0.3),
   `Retain%` (float 0..1 step 0.01, shown ×100). Wiki tooltips are quoted in
   section 4. Nothing else about Havok's semantics is public.

2. **V-HACD 4.1** (`indra/llphysicsextensionsos/llconvexdecompositionvhacd.cpp`,
   LGPL, written by Rye Mutt of Alchemy in 2025, merged into
   secondlife/viewer and also shipped by Firestorm). Used whenever
   `LL_HAVOK` is off, which is every third-party build without a Havok
   sublicense. Prebuilt from AlchemyViewer/3p-vhacd v4.1.0-r2. One stage,
   "Analyze", with these parameters (the Simplify panel is hidden in this
   mode):

   | Parameter | Type | Values | Default | Maps to V-HACD |
   |---|---|---|---|---|
   | Fill Mode | enum | Flood, Surface Only, Raycast | Flood | `m_fillMode` |
   | Voxel Resolution | enum | Low 200k, Normal 400k, High 800k, Very High 1.2M, Ultra 1.6M, Maximum 2M | 400k | `m_resolution` |
   | Num Hulls | 1..256 | | 8 | `m_maxConvexHulls` |
   | Num Vertices | 3..256 | | 32 | `m_maxNumVerticesPerCH` |
   | Error Tolerance | 0.0001..99 | | 1.0 | `m_minimumVolumePercentErrorAllowed` |

   Everything else stays at V-HACD defaults (`m_maxRecursionDepth` 10,
   `m_shrinkWrap` true, `m_minEdgeLength` 2, `m_findBestPlane` false,
   `m_asyncACD` true). `buildSingleHull`, `getMeshFromHull` and
   `generateSingleHullMeshFromMesh` all use V-HACD's `QuickHull` with a
   256-vertex cap.

This is the strongest argument for the owner's default architecture: a
faithful V-HACD 4.1 port reproduces the Analyze stage of every open-source
viewer build parameter for parameter, and the official Havok build cannot be
matched by anyone outside Linden Lab.

**The community's earlier replacement (confirmed lineage):**
FirestormViewer/3p-ndPhysicsStub (Nicky Dasmijn, 2012) wrapped Khaled
Mamou's original HACD (BSD) in LGPL glue. It exposed a single stage
"Decompose" whose enum parameters each had one value ("Default"), ignored
`setParam`, and built the single hull by retrying HACD with a ladder of
concavity values until it returned one cluster. Cool VL Viewer still uses
HACD. Nicky-D/ndMeshDecomposing is a later V-HACD experiment. None of this
is ported; it is listed for history and because its license (GPL/LGPL) rules
it out.

### 1.3 LibreMetaverse (commit 98b8bf8, 2026-12-30, version 3.5.1)

- `LibreMetaverse.Assets/ImportExport/Model.cs`: `ModelPrim` holds
  `Faces` (each `ModelFace` has `Vertices` of `Vertex { Position, Normal,
  TexCoord }` and `Indices`), `Scale`, `Position`, `Rotation`, optional
  `Skin`. `CreateAsset(creator, ModelAssetOptions)` builds the asset bytes.
  `BuildAsset` is private.
- `ModelPhysics.cs` (internal): its own quickhull producing a base hull of
  at most 255 points, selected at the prim's real scale; `Encode` writes
  `Min`/`Max`/`BoundingVerts` only. There is **no** writer for `HullList` /
  `Positions` anywhere in LibreMetaverse. The stub when no hull is made is a
  unit cube in the -0.5..0.5 domain.
- `LibreMetaverse.Rendering.MeshFoundry.MeshSubMeshAsConvexHulls` decodes
  `BoundingVerts` and `HullList`/`Positions` (the round-trip reader we will
  test against).
- `AssetMesh.Decode()` yields the inflated parts as an `OSDMap`.
- Two upload paths exist: `InventoryManager.UploadModelAsync` (new, takes
  `ModelAssetOptions { GenerateLods, LodReduction, GeneratePhysics }`) and
  the legacy `LibreMetaverse.ImportExport.ModelUploader` (`IncludePhysicsStub`,
  `UseModelAsPhysics`), which is what Radegast's `MeshUploadConsole` and
  Veles `UploadMeshViewModel` call today. Both always send
  `physics_shape_type = 2`.
- `LibreMetaverse.ModelFormats`: Collada, glTF and OBJ loaders behind
  `IModelLoader`, producing `ModelPrim`; glTF/OBJ/Collada export.
- `Vector3` is LibreMetaverse's own struct in `LibreMetaverse.Types`, not
  `System.Numerics.Vector3`. The adapter converts.
- Build conventions: `Directory.Build.props` with shared package metadata,
  central package versions, `LangVersion latest`, `Nullable enable`,
  SourceLink, snupkg, `IsAotCompatible` on net8+, NUnit, targets
  `netstandard2.1;net481;net8.0;net9.0;net10.0`, BSD-3 header block
  "Copyright (c) 2026, Sjofn LLC." on each file, CI on three OSes and three
  SDKs, release on `v*` tags with NuGet trusted publishing (`NuGet/login`).
  ZlibCore (the owner's smaller library) is the closer template for a
  single-purpose repo: one `ci.yml` with test matrix, pack, tag-check and
  OIDC publish; `THIRD_PARTY_NOTICES`; `EnablePackageValidation`.

**Gap:** LibreMetaverse has no public hook to supply a decomposition to
`CreateAsset` or to set `physics_shape_type` per instance. Section 2.4
proposes both a LibreMetaverse change and a no-change fallback (rewriting the
asset's `physics_convex` part).

### 1.4 Algorithms and existing packages

**V-HACD 4.1** (kmammou/v-hacd, BSD-3-Clause). README states the project is
no longer maintained. **Confirmed.** Single header `VHACD.h`, about 8,400
lines. Internal structure, in porting order:

| Component | Lines (approx.) | Notes |
|---|---|---|
| `Vect3`, `BoundsAABB`, `Vertex`, `Triangle` | 120-300 | trivial |
| `Googol` | 1432-1990 | 4-word arbitrary-precision float used for exact orientation predicates in the hull builder |
| `ConvexHull` + `ndNormalMap` | 1988-3488 | 3D hull by Julio Jerez (Newton Dynamics author), contributed under V-HACD's BSD license with a credit comment. Supports vertex cap and distance tolerance. |
| `KdTree`, `VertexIndex` | 3491-3940 | vertex welding |
| `AABBTree` | 4223-4900 | ray casts and closest point (Möller-Trumbore, RTCD 5.1.5) |
| `Volume` | 4904-5550 | voxelizer; grid dimension `max(32, 1.5 * resolution^0.33)` on the longest axis; fill modes flood fill, raycast fill (6 axis rays through the tree), surface only |
| `QuickHull` wrapper, `ShrinkWrap` | 5573-5676 | `ShrinkWrap` projects hull vertices to the closest source point within one voxel then rebuilds the hull with the vertex cap |
| `ThreadPool` | 5679-5795 | std::thread pool of 8 |
| `VoxelHull` | 5820-6725 | recursive binary split on the longest voxel axis (midpoint, or best-concavity plane when `findBestPlane`); terminates on volume error %, depth or `minEdgeLength` |
| `VHACDImpl` | 6771-7985 | centring and scaling input to unit cube, voxelize, recursive split, pairwise merge cost matrix with a priority queue, greedy merge down to `maxConvexHulls`, reduce each hull to `maxNumVerticesPerCH` with shrink wrap, rescale |
| `VHACDAsyncImpl` | 7995- | background-thread wrapper; not needed, .NET `Task` replaces it |

Determinism analysis of the native code: the three parallel sites are
fork-join with results gathered in list order, and each task is a pure
function of its inputs, so hull counts and coordinates do not depend on
thread timing. Two things are not deterministic across platforms or
compilers and must be handled in the port: iteration over
`std::unordered_map` when finalizing and when costing a merged hull, and
`std::pow` in the grid-dimension formula. Section 5 covers both.

**CoACD** (SarahWeiii/CoACD, MIT, C++17). Dependencies: OpenVDB (MPL-2.0),
Boost (BSL-1.0), TBB via OpenVDB (Apache-2.0), spdlog (MIT); vendored CDT
(MPL-2.0), Bullet `btConvexHullComputer` (zlib), Antti Kuukka's quickhull
(public domain), nanoflann (BSD-2). Monte Carlo tree search, stochastic but
reproducible with `seed`. A managed port is a multi-month project of its
own because of OpenVDB; the realistic second back end is a native-binary
package wrapping its C API, kept out of the core as the owner intends.

**MIConvexHull** 1.2.0 (MIT, netstandard1.0/2.0): exact n-dimensional hull
on boxed `double[]` vertices. No decomposition, no vertex cap, no shrink
wrap, and allocation-heavy for an inner loop that builds thousands of small
hulls. Not used; see 2.2.

**SharpMesh** (HiceS, MIT, netcoreapp3.1, last commit 2022): a voxel-box
decomposer that is not V-HACD, no NuGet package, abandoned. Not used.

**Is there a maintained NuGet package already?** No. The only managed
packages found are gmod-workshop's ConvexDecomposition.NET / VHACD.NET /
CoACD.NET, which are P/Invoke wrappers over native binaries for four RIDs,
with 5 commits and no users, and TVGL and MIConvexHull, which do exact hulls
only. Nothing offers pure managed approximate convex decomposition.

**NuGet IDs checked on 2026-12-30 (404 = free):** `HullForge`,
`HullForge.LibreMetaverse`, `HullForge.Cli`, `ConvexForge`, `HullSmith`,
`HullKit`, `MeshHulls`, `ConvexDecomposition`, `ConvexDecomp`,
`ApproxConvex`, `VHACD` are free. `Concavity` and `VHACD.Net` are taken.
GitHub has unrelated "hullforge" ship-design projects; that is a search
ambiguity, not a package conflict.

### 1.5 Sources

- https://wiki.secondlife.com/wiki/Mesh/Mesh_Asset_Format
- https://wiki.secondlife.com/wiki/Mesh/Mesh_physics
- https://wiki.secondlife.com/wiki/Mesh/Upload_Model_UI_reference
- secondlife/viewer @ c52f3f0: `indra/llprimitive/llmodel.cpp`,
  `indra/newview/llmeshrepository.cpp`, `llmodelpreview.cpp`,
  `llfloatermodelpreview.cpp`, `skins/default/xui/en/floater_model_preview.xml`,
  `strings.xml`, `indra/llphysicsextensionsos/*`, `indra/cmake/LLPhysicsExtensions.cmake`, `VHACD.cmake`, `autobuild.xml`
- FirestormViewer/phoenix-firestorm `indra/llphysicsextensionsos/llconvexdecomposition.h` (interface header)
- FirestormViewer/3p-ndPhysicsStub, Nicky-D/ndMeshDecomposing
- cinderblocks/libremetaverse @ 98b8bf8, cinderblocks/ZlibCore, cinderblocks/radegast
- kmammou/v-hacd (4.1), SarahWeiii/CoACD, DesignEngrLab/MIConvexHull, HiceS/SharpMesh
- gmod-workshop/ConvexDecomposition.NET
- nuget.org flat-container index for ID availability

---

## 2. Architecture

The owner's default is accepted. Points where this design argues are
marked.

### 2.1 Packages

| Package | Contents | Depends on |
|---|---|---|
| `HullForge` | `IConvexDecomposer`, `VhacdDecomposer` (managed port of V-HACD 4.1), convex hull builder, hull utilities (reduce, merge), mesh validation and repair, test-mesh generators (internal, exposed to tests) | nothing outside the BCL; `System.Memory` and `System.Numerics.Vectors` on the old targets |
| `HullForge.LibreMetaverse` | Second Life / OpenSimulator physics shape builder: base hull, Analyze and Simplify stage emulation, `physics_convex` encode and decode, asset patching, limits validation, `ModelPrim` conversion. Named for the library it extends rather than "SecondLife": the format is identical on OpenSimulator, and the name avoids Linden Lab's trademark on a published package id. | `HullForge`, `LibreMetaverse.Assets` (for `ModelPrim`, `OSD`, `AssetMesh`); not the `LibreMetaverse` client package |
| `HullForge.Cli` | `dotnet tool` `hullforge`: OBJ or glTF in, hulls out, report | `HullForge`, `LibreMetaverse.ModelFormats` for loading |
| later `HullForge.CoACD` | native CoACD wrapper | separate repo or folder, not in 0.x scope |

No native binaries in `HullForge` or `HullForge.LibreMetaverse`. No global
mutable state anywhere: a decomposer instance is immutable and thread-safe;
each call allocates its own working set.

### 2.2 Why port V-HACD's own hull builder instead of taking MIConvexHull

(argued) The hull builder is called thousands of times per decomposition
(every voxel patch, every merge-cost evaluation, every shrink wrap). It needs
a vertex cap and a distance tolerance with the exact semantics V-HACD uses,
or the output stops matching the reference. MIConvexHull has neither and
boxes every vertex. Porting Jerez's builder keeps the dependency list empty
and the output comparable. `Googol` is ported as is (four 64-bit words,
fixed layout) rather than replaced with `BigInteger`, so behaviour matches
and there is no allocation per predicate.

### 2.3 Where the Second Life stage model lives

(argued) The Havok-style stages (Analyze, Simplify) and their controls
(Method, Quality, Smooth, Retain%, Detail Scale) are Second Life UI
concepts. They live in `HullForge.LibreMetaverse`, implemented on top of
generic core operations: decompose with options, merge hulls to a count or
threshold, reduce hull vertices. The core exposes V-HACD's real parameters
under their real meanings. A generic .NET consumer never sees "Retain%".

### 2.4 Attaching results to LibreMetaverse

Two routes, both in the adapter:

1. **Preferred, needs a LibreMetaverse pull request:** add to
   `ModelAssetOptions` a `PhysicsShape` property of a new public type
   `ModelPhysicsShape { IReadOnlyList<Vector3> BaseHull; IReadOnlyList<IReadOnlyList<Vector3>> Hulls }`
   that `BuildAsset` encodes when present (`HullList`/`Positions` plus
   `BoundingVerts`), and make `UploadModelAsync` send
   `physics_shape_type = Prim` for prims that carry hulls. The adapter then
   just fills that object. The PR is small (encode loop mirrors the viewer)
   and belongs in LibreMetaverse because it is asset format code.
2. **Fallback that works today:** `PhysicsConvexCodec.ReplaceInAsset(byte[] asset, OSDMap block)`
   parses the header, swaps the `physics_convex` part, recomputes offsets and
   returns new bytes. The caller still has to set `physics_shape_type`
   itself (possible with the legacy `ModelUploader` only by editing its
   payload, so route 1 is the real answer for uploads).

The design assumes route 1 lands in LibreMetaverse before HullForge 0.1.0 is
declared useful for upload; route 2 ships regardless because it is also how
tests patch fixture assets.

### 2.5 Targets

`netstandard2.0;netstandard2.1;net481;net8.0;net9.0;net10.0`.

(argued, for) netstandard2.0 is cheap: net481 already forces the same
polyfills (`MathF`, `Math.Clamp`, `HashCode`, `Span` via `System.Memory`),
and the only extra cost is listing the TFM. It admits Unity and Mono
consumers, which is where a managed decomposer is most wanted. Dropped if
it ever forces an API compromise.

C# `latest`, `Nullable enable`, `IsAotCompatible` and `IsTrimmable` on
net8+, no reflection, no `dynamic`.

### 2.6 Project layout

```
HullForge.slnx
Directory.Build.props          shared metadata, like LibreMetaverse
Directory.Packages.props       central package versions
global.json                    sdk 8.0, rollForward latestMajor
src/HullForge/
src/HullForge.LibreMetaverse/
src/HullForge.Cli/
tests/HullForge.Tests/                 NUnit unit + property tests
tests/HullForge.LibreMetaverse.Tests/  round trips through LibreMetaverse
tests/HullForge.Reference/             golden V-HACD outputs (JSON) + comparer
benchmarks/HullForge.Benchmarks/       BenchmarkDotNet
tools/reference-vhacd/                 CMake harness that dumps native V-HACD hulls to JSON (run by hand, output committed)
docs/DESIGN.md, STATUS.md, ADITI-CHECKLIST.md, RADEGAST.md (later)
THIRD-PARTY-NOTICES.md, CHANGELOG.md, README.md, LICENSE.txt, icon.png
.github/workflows/ci.yml
```

---

## 3. Public API

Namespaces: `HullForge`, `HullForge.Vhacd`, `HullForge.Geometry`,
`HullForge.LibreMetaverse`. All public math types are `System.Numerics.Vector3`
(float) or scalars; internals are `double`.

### 3.1 Core types

```csharp
namespace HullForge;

/// Indexed triangle mesh. Positions are copied on construction; the object is immutable.
public sealed class TriangleMesh
{
    public TriangleMesh(ReadOnlySpan<Vector3> positions, ReadOnlySpan<int> triangleIndices);
    public static TriangleMesh FromInterleaved(ReadOnlySpan<float> xyz, ReadOnlySpan<int> indices);
    public static TriangleMesh FromInterleaved(ReadOnlySpan<double> xyz, ReadOnlySpan<int> indices);
    public ReadOnlyMemory<Vector3> Positions { get; }
    public ReadOnlyMemory<int> Indices { get; }      // 3 per triangle, counter-clockwise outward
    public int TriangleCount { get; }
    public BoundingBox Bounds { get; }
}

public sealed class ConvexHull
{
    public ReadOnlyMemory<Vector3> Vertices { get; }  // every vertex is on the hull
    public ReadOnlyMemory<int> Indices { get; }       // triangles, counter-clockwise outward
    public double Volume { get; }
    public Vector3 Centroid { get; }
    public BoundingBox Bounds { get; }
    public static ConvexHull Compute(ReadOnlySpan<Vector3> points, int maxVertices = int.MaxValue);
    public bool TryValidate(out HullValidationError error);   // convex, outward winding, closed, Euler characteristic 2
}

public sealed class DecompositionResult
{
    public IReadOnlyList<ConvexHull> Hulls { get; }
    public DecompositionStatistics Statistics { get; }  // input triangles, voxel grid size, hulls before merge, volume error %, elapsed per stage
    public IReadOnlyList<MeshDiagnostic> Diagnostics { get; } // repairs applied, triangles dropped, warnings
}

public enum FillMode { FloodFill, SurfaceOnly, Raycast }

public sealed record DecompositionOptions
{
    public int MaxHulls { get; init; } = 64;
    public int MaxVerticesPerHull { get; init; } = 64;
    public int Resolution { get; init; } = 400_000;            // voxel budget, V-HACD meaning
    public double MinVolumeErrorPercent { get; init; } = 1.0;
    public int MaxRecursionDepth { get; init; } = 10;
    public bool ShrinkWrap { get; init; } = true;
    public FillMode FillMode { get; init; } = FillMode.FloodFill;
    public int MinEdgeLength { get; init; } = 2;
    public bool FindBestPlane { get; init; } = false;
    public int MaxDegreeOfParallelism { get; init; } = 0;      // 0 = processor count, 1 = single thread
    public MeshRepairOptions Repair { get; init; } = MeshRepairOptions.Default;
    public static DecompositionOptions Default { get; }
    public void Validate();                                     // throws ArgumentOutOfRangeException with the field name
}

public readonly record struct DecompositionProgress(
    DecompositionStage Stage, double StageProgress, double OverallProgress, string Operation);

public interface IConvexDecomposer
{
    string Name { get; }
    DecompositionResult Decompose(TriangleMesh mesh, DecompositionOptions? options = null,
        IProgress<DecompositionProgress>? progress = null, CancellationToken cancellationToken = default);
}

public static class ConvexDecomposition
{
    public static IConvexDecomposer Default { get; }   // a VhacdDecomposer
    public static DecompositionResult Decompose(TriangleMesh mesh, DecompositionOptions? options = null);
    public static Task<DecompositionResult> DecomposeAsync(TriangleMesh mesh, DecompositionOptions? options = null,
        IProgress<DecompositionProgress>? progress = null, CancellationToken cancellationToken = default);
}

public static class HullTools
{
    public static ConvexHull Reduce(ConvexHull hull, int maxVertices);
    public static ConvexHull Combine(ConvexHull a, ConvexHull b);
    public static IReadOnlyList<ConvexHull> MergeToCount(IReadOnlyList<ConvexHull> hulls, int targetCount, CancellationToken ct = default);
    public static IReadOnlyList<ConvexHull> MergeByConcavity(IReadOnlyList<ConvexHull> hulls, double maxConcavity, CancellationToken ct = default);
    public static double Concavity(ConvexHull a, ConvexHull b, double referenceVolume);  // V-HACD's merge cost
}
```

`DecomposeAsync` is `Task.Run` over the synchronous call with
`ConfigureAwait(false)`; progress reaches the caller through whatever
`IProgress<T>` they pass (`Progress<T>` marshals to the captured UI
context). `VhacdDecomposer` in `HullForge.Vhacd` implements
`IConvexDecomposer` and has no other public members, so the only public
surface of the port is the options record.

### 3.2 Validation and repair (`HullForge.Geometry`)

```csharp
public sealed record MeshRepairOptions
{
    public bool RemoveNonFinite { get; init; } = true;        // triangles touching NaN/Inf vertices are dropped and reported
    public bool RemoveDegenerateTriangles { get; init; } = true;
    public double DegenerateAreaFactor { get; init; } = 1e-6;  // scale-invariant: area <= factor * (triangle's own longest edge)^2 (M2: the viewer's own formula mixes units and only holds together at Second Life's narrow prim-size range; not ported into the generic core)
    public bool WeldVertices { get; init; } = true;            // V-HACD welds identical positions anyway; this reports it
    public bool ValidateIndices { get; init; } = true;         // out of range index => MeshValidationException
    public static MeshRepairOptions Default { get; }
    public static MeshRepairOptions None { get; }              // strict: any problem throws
}

public static class MeshValidator
{
    public static MeshValidationReport Validate(TriangleMesh mesh);   // manifold/open/flat/tiny/duplicate findings, never throws
    public static TriangleMesh Repair(TriangleMesh mesh, MeshRepairOptions options, out IReadOnlyList<MeshDiagnostic> applied);
}

public sealed class MeshValidationException : Exception { public IReadOnlyList<MeshDiagnostic> Diagnostics { get; } }
```

Open and non-manifold meshes are not errors: voxelization handles them
(that is what `FillMode.Raycast` is for). The report says so, and the
Second Life adapter turns the relevant findings into advice ("open mesh:
Close Holes recommended").

### 3.3 LibreMetaverse adapter (`HullForge.LibreMetaverse`)

```csharp
namespace HullForge.LibreMetaverse;

public static class MeshPhysicsLimits { public const int MaxHulls = 256; public const int MaxVerticesPerHull = 256; public const int MinVerticesPerHull = 4; }

public sealed class PhysicsDecomposition      // what goes into one physics_convex block
{
    public IReadOnlyList<Vector3> BaseHull { get; }               // 4..256 points
    public IReadOnlyList<IReadOnlyList<Vector3>> Hulls { get; }   // 0..256 hulls of 4..256 points
    public void Validate();                                        // throws with a message naming the limit
}

public sealed record AnalyzeOptions   // the open-source viewer's Analyze panel, exact
{
    public FillMode FillMode { get; init; } = FillMode.FloodFill;
    public VoxelResolution Resolution { get; init; } = VoxelResolution.Normal;  // Low..Maximum, same six values
    public int MaxHulls { get; init; } = 8;
    public int MaxVerticesPerHull { get; init; } = 32;
    public double ErrorTolerancePercent { get; init; } = 1.0;
    // Havok-style presets expressed in the terms above; see section 4
    public static AnalyzeOptions FromHavokStyle(HavokMethod method, HavokQuality quality, bool closeHoles);
}

public sealed record SimplifyOptions
{
    public SimplifyMethod Method { get; init; }       // RetainPercent or DetailScale
    public double RetainPercent { get; init; } = 1.0; // 0..1, hull count fraction
    public double DetailScale { get; init; } = 0.1;   // merge threshold, see 4.3
}

public static class PhysicsShapes
{
    public static TriangleMesh ToTriangleMesh(ModelPrim prim);       // all faces, LibreMetaverse Vector3 -> System.Numerics
    public static IReadOnlyList<Vector3> BuildBaseHull(TriangleMesh mesh);   // quickhull, <=256 verts; box fallback like the viewer
    public static PhysicsDecomposition Analyze(TriangleMesh mesh, AnalyzeOptions options,
        IProgress<DecompositionProgress>? progress = null, CancellationToken ct = default);
    public static PhysicsDecomposition Simplify(PhysicsDecomposition input, SimplifyOptions options, CancellationToken ct = default);
    public static Task<PhysicsDecomposition> AnalyzeAsync(...);
}

public static class PhysicsConvexCodec
{
    public static OSDMap Encode(PhysicsDecomposition d);             // Min/Max/BoundingVerts/HullList/Positions
    public static PhysicsDecomposition Decode(OSDMap block);
    public static byte[] ReplaceInAsset(byte[] meshAsset, OSDMap physicsConvex);   // header rewrite
}
```

---

## 4. Second Life behaviour: matched, approximated, not offered

### 4.1 Exact parity: the open-source viewer's Analyze stage

`AnalyzeOptions` is the VHACD panel one to one (table in 1.2). Given the
same input triangles, HullForge aims to produce the same hull count and
vertices as a Firestorm or Alchemy build up to floating-point rounding; the
reference-comparison tests in section 7 measure this. The open-source viewer
also uses the ported V-HACD `QuickHull` for the base hull, so
`BuildBaseHull` matches it exactly in method.

### 4.2 Havok Analyze controls, emulated

The wiki tooltips, quoted:

- Method: "Select a decomposition method for the model. Each method is best
  suited to a particular type of shape". Surface: "best for curved, organic
  shapes, such as an animal body". Solid: "best for objects with sharp
  angles and a clear inside and outside, like buildings". Wrap: "best for
  very complex shapes, such as trees and branches".
- Quality: "Select how much combining and overlap reduction is performed on
  the hulls at the decomposition stage". Values Preview and High.
- Smooth: "Set the tolerance to which coplanar triangles are merged. The
  value is the angle between adjacent triangles for which merging is
  permitted."
- Close Holes (slow): "Select to fill any holes in the physical
  representation of the model".

| Havok control | HullForge | Fidelity |
|---|---|---|
| Method = Solid | `FillMode.FloodFill` | approximate: same intent (closed solid interior) |
| Method = Surface | `FillMode.SurfaceOnly` | approximate: hulls follow the surface voxels, interior ignored |
| Method = Wrap | `FillMode.Raycast` | approximate: robust interior classification for leaky, thin or complex meshes |
| Quality = Preview / High | `VoxelResolution.Low` with `MaxRecursionDepth` 6 / `VoxelResolution.High` with depth 10 | approximate: trades time for accuracy as the tooltip describes, but Havok's "combining and overlap reduction" is not what a voxel method does |
| Close Holes | forces `FillMode.Raycast` | approximate: raycast fill classifies interior despite holes, which is the user-visible effect |
| Smooth (Cosine%) | **not offered** | a coplanar-merge pre-pass has no effect on a voxelizer; exposing it would be a setting that does nothing |

`FromHavokStyle` exists so a UI can keep the familiar three-way choice;
its documentation says exactly the above.

### 4.3 Havok Simplify controls, emulated

| Havok control | HullForge | Fidelity |
|---|---|---|
| Retain% (0..100) | `MergeToCount(hulls, max(1, round(retain * count)))` using V-HACD's merge cost | approximate: 0% gives one hull (as the base-hull trick relies on), 100% leaves the set alone, in between removes the cheapest merges first |
| Detail Scale | `MergeByConcavity(hulls, detailScale * referenceVolume)` | approximate: lower values keep more hulls, as the UI reference says ("preserve fine details at lower values") |
| Method = Better Detail | same as Detail | **not distinguished**; documented |
| Passes (Combine Quality) | **not offered** | nothing in the merge formulation corresponds to passes; a repeated merge is idempotent |

Simplify always re-reduces each surviving hull to the vertex cap and
re-validates the 256/256/4 limits.

### 4.4 Base hull

`BuildBaseHull` is quickhull over every vertex of the physics source mesh
(physics model, else lowest available LOD, in the viewer's order) with a
256-vertex cap, falling back to the 8-corner box when the points are
coplanar, exactly as the open-source viewer does. The Havok build's
"Preview decomposition then Retain% 0" is not reproduced; its result is
also one hull of at most 256 vertices, so the output shape is equivalent in
kind but not in vertex placement.

### 4.5 Physics cost

Not computed. The wiki's formula is published as an image, it states its
triangle term is out of date, and the simulator returns `physics_cost` in
the upload fee quote anyway. The adapter reports hull count and total hull
vertices, which are the inputs a user can act on; the Aditi checklist
compares the server's figure against the official viewer.

---

## 5. Determinism, threading, cancellation

Requirement: identical bytes out for identical input and options, on any
thread count, and across OS and CPU architecture where the .NET runtime
gives IEEE-754 double semantics (all supported targets do; no x87 paths).

Rules for the port:

1. Only `+ - * /`, `Math.Sqrt`, comparisons and integer arithmetic inside
   geometry. `Math.Sqrt` is correctly rounded everywhere. No `Math.Pow`,
   `Exp`, `Log` or trig in anything that influences output. V-HACD's one
   `pow(resolution, 0.33)` becomes an integer search for the same value,
   documented as such, with a test pinning the resulting grid dimension for
   the six resolution presets against the native code.
2. No `Dictionary`/`HashSet` iteration order ever reaches output. Hulls are
   kept in a list ordered by creation id; the merge queue breaks ties on
   (concavity, idA, idB).
3. Parallelism is fork-join with a fixed work list and results written to
   pre-allocated slots by index; the join happens before anything reads
   them. The three sites are the plane-split batch, the cost matrix and the
   per-merge re-costing. `MaxDegreeOfParallelism` only changes which thread
   runs a slot. Worker threads come from `Task.Run` on the thread pool with
   a `SemaphoreSlim` bound; no dedicated threads, no statics.
4. No floating-point reductions in parallel (sums are always sequential in
   index order).
5. `float` to `double` conversion of input happens once, at the boundary,
   and output is rounded to `float` once.

Tests: run the same decomposition at 1, 2, 4 and max threads and compare
serialized output byte for byte; run on the three CI operating systems and
compare committed hashes of the hull output for the fixture set (x64 Linux
and Windows, arm64 macOS).

Cancellation is checked between voxel slabs, between plane splits, between
cost tasks and between merges; it throws `OperationCanceledException` from
the calling thread after joining outstanding work. Progress follows V-HACD's
stages with the same stage names so a UI built for the viewer's messages
looks familiar.

---

## 6. Mesh validation and repair

Behaviour per finding, with `MeshRepairOptions.Default`:

| Input problem | Behaviour |
|---|---|
| NaN or infinite coordinate | triangles touching it dropped, diagnostic `NonFiniteVertex`; with repair off, `MeshValidationException` |
| Index out of range or triangle count not a multiple of 3 | always `MeshValidationException` (cannot be guessed) |
| Degenerate triangle (viewer's area rule) | dropped, diagnostic |
| Duplicate positions | welded, diagnostic (count only) |
| Fewer than 4 non-coplanar points after repair | `MeshValidationException` with `FlatOrEmpty`; the Second Life adapter catches this and produces the box hull like the viewer |
| Open or non-manifold mesh | allowed; report lists boundary edge count and non-manifold edge count; `FillMode.FloodFill` may hollow it out, so the result carries a warning suggesting `Raycast` |
| Extremely thin part (voxel grid collapses to minimum 32 on the long axis and 2 on others) | allowed; warning with the voxel dimensions |
| Huge coordinates | fine; input is centred and scaled to the unit cube internally as V-HACD does |

---

## 7. Testing strategy

Frameworks: NUnit (matches the owner's repos), CsCheck (MIT) for
property tests, BenchmarkDotNet. Goldens are plain JSON.

1. **Hull validity**, every hull from every test: convex (every vertex is
   behind or on every face plane within tolerance), outward counter-clockwise
   winding (signed volume positive), closed (every edge used twice in
   opposite directions), Euler characteristic 2, vertex count within the
   requested cap, no duplicate vertices.
2. **Generated fixtures** (code, committed as generators, not files): box,
   sphere, torus, L-bracket, U-channel, hollow cylinder, thin plate, stair
   steps, two disjoint boxes, box with a hole, open hemisphere, a mesh with
   NaNs, a mesh with degenerate slivers, a 65k-vertex sphere, and Second Life
   prims produced by `LibreMetaverse.PrimMesher` (BSD) in the LibreMetaverse
   test project.
3. **Reference comparison**: `tools/reference-vhacd` builds the native
   V-HACD 4.1 test app once (CMake, by hand, not in CI) and dumps hulls for
   each fixture and option set to JSON. Committed goldens. Metrics compared:
   hull count equal, per-hull vertex counts equal, volume error (|V_hulls -
   V_mesh| / V_mesh) within 0.5 percentage points of the reference, max
   distance from hull vertices to the source surface within one voxel, and
   point-set Hausdorff distance between matched hulls below one voxel. Exact
   coordinate equality is reported, not asserted, because the C++ compiler
   may contract to FMA.
4. **Property tests**: random closed meshes (convex polytopes, unions of
   boxes) keep volume error under tolerance; random corruptions (index out
   of range, NaN injection, duplicate triangles, zero-area triangles) either
   repair with a diagnostic or throw `MeshValidationException`, never
   anything else; determinism property (same seed, two runs, same bytes).
5. **Second Life round trips**: encode with `PhysicsConvexCodec`, decode
   with `LibreMetaverse.Rendering.MeshFoundry.MeshSubMeshAsConvexHulls` and
   with the codec, compare in quantized space; patch a real asset built by
   `ModelPrim.CreateAsset` and decode it with `AssetMesh.Decode`; limits
   enforcement (257 hulls, 257 vertices, 3-point hull, flat hull) each
   produce the documented error.
6. **Benchmarks**: box, torus, 65k sphere at Low and Normal resolution,
   1 and all threads; allocations tracked.
7. **CLI smoke test** in CI: decompose a generated OBJ, check the report.

The Aditi manual checklist is `docs/ADITI-CHECKLIST.md`.

---

## 8. Packaging, repository layout, CI

- License BSD-3-Clause, `LICENSE.txt` with "Copyright (c) 2026, Sjofn LLC"
  and the LibreMetaverse wording; per-file header block identical in form
  to LibreMetaverse's.
- `Directory.Build.props`: Version 0.1.0, Authors "Sjofn LLC", Company,
  Copyright, `PackageLicenseExpression`, `PackageProjectUrl`,
  `RepositoryUrl`, `PublishRepositoryUrl`, `EmbedUntrackedSources`,
  `ContinuousIntegrationBuild` on CI, `Deterministic`, SourceLink GitHub,
  `IncludeSymbols` + `snupkg`, `GenerateDocumentationFile`,
  `EnablePackageValidation`, `PackageIcon` (placeholder PNG), per-project
  README packed.
- `CHANGELOG.md` Keep-a-Changelog style starting at 0.1.0 Unreleased.
- `README.md` in the LibreMetaverse style: short description, install line,
  package table, one code sample, a sentence on what is and is not Havok.
- `.github/workflows/ci.yml` modelled on ZlibCore: push/PR/tag triggers;
  test matrix ubuntu/windows/macos on SDK 10.x (net481 tests run on Windows
  only); pack job; publish job only on tags matching `v?[0-9]+.[0-9]+.[0-9]+*`
  that checks the tag equals the project version, logs in with
  `NuGet/login@v1` (OIDC trusted publishing, user `cinderblocks`), pushes
  `.nupkg` (symbols go along), creates a GitHub release. No secrets in the
  repository; the owner configures the trusted-publishing policy on
  nuget.org and pushes the tag.
- `dotnet tool` packaging for the CLI (`PackAsTool`, command `hullforge`).

---

## 9. Licenses and third-party notices

| Component | License | Use |
|---|---|---|
| V-HACD 4.1 (Khaled Mamou) | BSD-3-Clause | ported; notice and copyright retained in `THIRD-PARTY-NOTICES.md` and in the header of each ported file |
| Convex hull by Julio Jerez inside V-HACD | distributed under V-HACD's BSD-3 with a credit comment | ported; credit kept |
| Second Life viewer (`llmodel.cpp`, `llmeshrepository.cpp`, `llphysicsextensionsos`) | LGPL-2.1 | **read only**; format facts and parameter tables were derived from it; no code copied or translated |
| LLConvexDecomposition interface header | LGPL-2.1 | read only; HullForge does not implement or mirror it |
| 3p-ndPhysicsStub, ndMeshDecomposing | GPL-2 / LGPL | read only, nothing used |
| HACD (original) | BSD-3 | not used |
| LibreMetaverse | BSD-3-Clause | dependency of the adapter and CLI |
| ZlibCore (transitive via LibreMetaverse) | BSD-3-Clause | transitive only |
| CoreJ2K (transitive via ModelFormats, CLI only) | BSD-2 | transitive only |
| NUnit, CsCheck, BenchmarkDotNet | MIT | test/bench only |
| CoACD and its dependencies | MIT, MPL-2.0 (OpenVDB, CDT), Apache-2.0 (TBB), BSL, zlib, BSD-2, public domain | not in scope; recorded for the future wrapper package, which would ship native binaries under those terms |

Transitive dependency check is a CI step (`dotnet list package
--include-transitive`) plus a committed `THIRD-PARTY-NOTICES.md` reviewed at
each release.

---

## 10. Milestone plan

One milestone per session. Each ends with `docs/STATUS.md` updated, tests
passing, and a small set of commits. "Strong model" marks the milestones
that should run on the most capable model; the rest can run on a cheaper
one with this document and STATUS.md as the only context.

### M1. Repository skeleton (cheap)
- Goal: a buildable solution with the public types from section 3 as
  compiling stubs that throw `NotImplementedException`, test project with
  one passing test, CI green on three OSes, packaging metadata complete.
- Files: everything in 2.6 except algorithm code; `THIRD-PARTY-NOTICES.md`
  with the V-HACD notice; `CHANGELOG.md`; icon placeholder.
- Public API affected: all of section 3 introduced as signatures.
- Acceptance: `dotnet build` and `dotnet pack` succeed for all TFMs;
  `dotnet test` runs on Windows, Linux, macOS in CI; `PackageValidation`
  passes; no package references other than `System.Memory`,
  `System.Numerics.Vectors`, `Microsoft.SourceLink.GitHub`,
  `Microsoft.Bcl.HashCode` on the old targets.
- Out of scope: any geometry.

### M2. Geometry foundations and fixtures (medium)
- Goal: `TriangleMesh`, `BoundingBox`, internal `Vec3d`, `MeshValidator`,
  `MeshRepair`, fixture generators.
- Files: `src/HullForge/Geometry/*`, `tests/HullForge.Tests/Fixtures/*`,
  `tests/HullForge.Tests/Geometry/*`.
- Acceptance: every behaviour row in section 6 has a test; fixtures listed
  in 7.2 generate and validate; property tests for corruption handling.
- Out of scope: hulls, voxels.

### M3. Convex hull (strong model)
- Goal: port `Googol`, `ConvexHull` (Jerez), `ndNormalMap`, the `QuickHull`
  facade with vertex cap and tolerance, volume and centroid; public
  `ConvexHull.Compute` and `TryValidate`.
- Files: `src/HullForge/Vhacd/Googol.cs`, `JerezConvexHull.cs`,
  `NormalMap.cs`, `src/HullForge/ConvexHull.cs`.
- Acceptance: validity checks of 7.1 on hulls of every fixture and of 10k
  random point clouds; vertex-cap hulls contain all input points within
  tolerance; cube and sphere volumes match analytic values; degenerate
  inputs (collinear, coplanar, duplicates) return null/throw as specified;
  hull of 100k points under 100 ms on CI.
- Out of scope: voxelization.

### M4. Voxelizer and AABB tree (medium, strong if time allows)
- Goal: port `AABBTree` (build, ray trace, closest point), `Volume`
  (voxelize, flood fill, raycast fill, surface only), `VertexIndex`/`KdTree`
  welding.
- Files: `src/HullForge/Vhacd/AabbTree.cs`, `Volume.cs`, `VertexIndex.cs`.
- Acceptance: voxel counts for the fixture set match goldens dumped from
  the native code for all three fill modes; grid dimensions for the six
  resolution presets match (pins the `pow` replacement); open hemisphere
  flood-fills to surface-only but raycast-fills an interior.
- Out of scope: splitting.

### M5. Recursive decomposition, single-threaded (strong model)
- Goal: port `VoxelHull` (voxel mesh build, split plane, concavity search,
  plane split, completion test), `ShrinkWrap`, and `VhacdDecomposer` end
  to end without the merge phase (MaxHulls = unlimited path).
- Files: `src/HullForge/Vhacd/VoxelHull.cs`, `ShrinkWrap.cs`,
  `VhacdDecomposer.cs`, `tests/HullForge.Reference/*`, `tools/reference-vhacd/*`.
- Acceptance: for each fixture, hull count before merge equals the golden;
  volume error and surface distance within the section 7.3 tolerances;
  cancellation stops within 100 ms on the 65k sphere; progress events
  monotonic.
- Out of scope: threads, merge.

### M6. Merge phase and finalization (strong model)
- Goal: cost matrix, priority queue with deterministic tie-break, greedy
  merge, reduce-to-cap with shrink wrap, output ordering; `HullTools`.
- Files: `src/HullForge/Vhacd/Merge.cs`, `src/HullForge/HullTools.cs`.
- Acceptance: full parity metrics against goldens for the default options
  and for the five open-source-viewer presets; `MergeToCount(…, 1)` yields
  one hull equal to the hull of all vertices; hull order stable.
- Out of scope: threads.

### M7. Deterministic parallelism (strong model)
- Goal: bounded fork-join scheduler, three parallel sites, `MaxDegreeOfParallelism`.
- Files: `src/HullForge/Vhacd/WorkScheduler.cs`, edits in VoxelHull/Merge.
- Acceptance: byte-identical results at 1/2/4/max threads for every fixture
  and option set; cross-OS hashes committed and checked in CI; speed-up of
  at least 2x on the 65k sphere with 4 threads; no thread leaks (test runs
  under a thread-count assertion); cancellation while parallel joins
  cleanly.
- Out of scope: new API.

### M8. Public API polish and samples (medium)
- Goal: one-call and async paths, XML docs on every public member, README
  samples that compile (a `samples/` console project), `Statistics` filled,
  analyzer clean (`TreatWarningsAsErrors`).
- Acceptance: `DecomposeAsync` does not block the calling thread (test with
  a single-threaded `SynchronizationContext`); docs build with zero CS1591.

### M9. LibreMetaverse adapter (medium)
- Goal: everything in 3.3 and section 4; LibreMetaverse round trips.
- Files: `src/HullForge.LibreMetaverse/*`, `tests/HullForge.LibreMetaverse.Tests/*`.
- Acceptance: section 7.5 tests; `PrimMesher` prims decompose within
  limits; encode of a 256-vertex hull writes `HullList` byte 0; a flat hull
  expands its domain and round-trips; the Havok-style mapping table in 4.2
  and 4.3 is reproduced in XML docs; a LibreMetaverse pull request for route
  1 of 2.4 is drafted in `docs/LMV-PR.md`.
- Out of scope: Radegast, uploading.

### M10. CLI (cheap)
- Goal: `hullforge decompose in.obj|in.gltf|in.glb --out hulls.obj|hulls.json --report`
  with the core options as flags, `--sl` to apply the Second Life limits
  and emit the `physics_convex` block as a file, exit codes, progress on
  stderr.
- Acceptance: CI smoke test; `--help` lists every option with its default;
  deterministic output file bytes across two runs.

### M11. Benchmarks and property-test hardening (medium)
- Goal: BenchmarkDotNet project, allocation budget documented in README,
  property tests expanded (CsCheck shrinking on failures), a short fuzz
  loop over corrupt OBJ files in the CLI test.
- Acceptance: benchmark results table committed to `docs/BENCHMARKS.md`
  with machine description; no regression gate yet (numbers only).

### M12. Release 0.1.0 (cheap)
- Goal: CHANGELOG entry, README final, package READMEs, trusted publishing
  policy instructions in `docs/RELEASING.md`, dry run of the tag workflow
  with `workflow_dispatch`, then the owner pushes `v0.1.0`.
- Acceptance: packages produced by CI install into a fresh console app on
  net8.0 and net481 and decompose a cube.

### M13. Radegast proposal (cheap, document only)
- Goal: `docs/RADEGAST.md` per section 11, after the owner has tried 0.1.0.

---

## 11. Radegast (placeholder)

Not designed yet, by the owner's instruction. Facts gathered so the later
proposal is grounded: Radegast (LGPL-3.0) has `MeshUploadConsole`
(WinForms, OpenTK 3.3 GL control available) and the Avalonia "Veles"
`UploadMeshViewModel`; both call the legacy `ModelUploader` with
`IncludePhysicsStub = true`. The proposal will cover: a physics tab with
the open-source viewer's five Analyze controls and the two honest Simplify
controls, a hull preview that explodes hulls along a slider as the viewer's
"Preview Spread" does, per-prim hull and vertex counts against the 256
limits, and the switch to `UploadModelAsync` with `ModelAssetOptions.PhysicsShape`.

---

## 12. Open questions for the owner

1. **Package names.** Recommendation: `HullForge`, `HullForge.LibreMetaverse`,
   `HullForge.Cli` (tool command `hullforge`), and reserve the `HullForge.`
   prefix on nuget.org. Alternatives that are free: `ConvexForge`,
   `HullSmith`, `HullKit`, `MeshHulls`.
2. **LibreMetaverse change** (2.4 route 1). Approve drafting that PR as
   part of M9, or keep HullForge independent and rely on asset patching
   only?
3. **netstandard2.0**: keep (recommended) or drop?
4. **Havok-style presets**: ship `FromHavokStyle` with the mapping in 4.2,
   or expose only the open-source viewer's controls and leave the Havok
   vocabulary to UIs?
5. **Reference goldens**: the native V-HACD harness has to be built once on
   the owner's machine (CMake and a C++ compiler). Acceptable, or should the
   goldens come from a GitHub Actions job that builds the C++ on demand?
6. **Test models**: generated fixtures only (recommended), or also a few
   CC0 models committed as files?
