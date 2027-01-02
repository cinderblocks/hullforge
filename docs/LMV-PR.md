# Proposed LibreMetaverse change: a physics decomposition hook in `ModelAssetOptions`

Status: draft, not submitted. Written against cinderblocks/libremetaverse commit 98b8bf8
(LibreMetaverse.Assets 3.5.2), the version HullForge currently depends on. This is
DESIGN.md section 2.4's route 1.

## The gap, confirmed against the current source

`LibreMetaverse.Assets/ImportExport/Model.cs`:

- `ModelPrim.CreateAsset(UUID creator, ModelAssetOptions options, CancellationToken ct = default)`
  does, today:
  ```csharp
  List<Vector3>? hull = null;
  if (options.GeneratePhysics && Skin == null)
      hull = ModelPhysics.BaseHull(this);

  BuildAsset(creator, lods, hull);
  ```
- `BuildAsset`'s physics_convex part is `hull != null ? ModelPhysics.Encode(hull) : PhysicsStub()`.
- `ModelPhysics.Encode(List<Vector3> hull)` (internal) writes only `Min`, `Max`, and
  `BoundingVerts` - there is no writer anywhere in LibreMetaverse for `HullList` /
  `Positions`, and no public hook to supply one. `BuildAsset` itself is `private`.

So today, an uploader using `LibreMetaverse.Assets` can get a box stub or a single
base-hull physics shape, and nothing else. A caller that has already computed a real
decomposition (what `HullForge.LibreMetaverse.PhysicsShapes.Analyze` produces) has no way
to get it into the asset short of `PhysicsConvexCodec.ReplaceInAsset` patching the bytes
after the fact - which works (HullForge ships it, and a test round-trips it through a
real `ModelPrim`-built asset and `AssetMesh.Decode()`), but it means building the asset
twice: once through `CreateAsset`, then rewriting the one part.

## Proposed change

### 1. A new public type, next to `ModelAssetOptions`

```csharp
namespace LibreMetaverse.ImportExport
{
    /// <summary>A physics shape to encode directly, instead of the automatic single base hull.</summary>
    public sealed class ModelPhysicsShape
    {
        public ModelPhysicsShape(IReadOnlyList<Vector3> baseHull, IReadOnlyList<IReadOnlyList<Vector3>> hulls)
        {
            BaseHull = baseHull;
            Hulls = hulls;
        }

        /// <summary>4 to 256 points, in the model's own units (the same space <see cref="ModelPhysics.BaseHull"/> already works in).</summary>
        public IReadOnlyList<Vector3> BaseHull { get; }

        /// <summary>0 to 256 hulls, each 4 to 256 points.</summary>
        public IReadOnlyList<IReadOnlyList<Vector3>> Hulls { get; }
    }
}
```

This is deliberately the same shape as HullForge's own `PhysicsDecomposition`, just typed
in `LibreMetaverse.Vector3` instead of `System.Numerics.Vector3` - the adapter's job is
exactly that conversion, which `PhysicsConvexCodec`'s `ToLmv`/`FromLmv` helpers already do
for the encode path.

### 2. `ModelAssetOptions.PhysicsShape`

```csharp
/// <summary>
/// A physics shape to encode as-is, instead of generating the automatic single base hull.
/// Null (the default) keeps today's behavior: <see cref="GeneratePhysics"/> decides between
/// <see cref="ModelPhysics.BaseHull"/> and the box stub. When set, this is used regardless of
/// <see cref="GeneratePhysics"/>.
/// </summary>
public ModelPhysicsShape? PhysicsShape { get; set; }
```

### 3. `CreateAsset`'s body

```csharp
List<Vector3>? hull = null;
List<Vector3>[]? hulls = null;
if (options.PhysicsShape != null && Skin == null)
{
    hull = options.PhysicsShape.BaseHull.ToList();
    hulls = options.PhysicsShape.Hulls.Select(h => h.ToList()).ToArray();
}
else if (options.GeneratePhysics && Skin == null)
{
    hull = ModelPhysics.BaseHull(this);
}

BuildAsset(creator, lods, hull, hulls);
```

(A rigged prim keeps today's rule of falling back to the stub - `Skin == null` stays the
gate on both branches, matching the existing comment on `CreateAsset`: "A rigged prim has
no physics shape worth making and keeps the stub.")

### 4. `BuildAsset` and `ModelPhysics.Encode`

`BuildAsset` gains a fourth parameter (`List<Vector3>[]? hulls`) and its physics_convex
line becomes roughly:

```csharp
parts.Add(new KeyValuePair<string, byte[]>("physics_convex", Helpers.ZCompressOSD(
    hull != null ? ModelPhysics.Encode(hull, hulls) : PhysicsStub())));
```

`ModelPhysics.Encode` gains an optional `List<Vector3>[]? hulls` parameter. When given,
it writes `HullList`/`Positions` the same way HullForge's own `PhysicsConvexCodec.Encode`
already does: one `Min`/`Max` domain across the base hull and every hull together
(expanding a degenerate axis before quantizing - HullForge's own `PhysicsConvexCodec`
already had to solve this, and the fix is three lines), a `HullList` byte per hull (0
meaning 256), and `Positions` as each hull's quantized points back to back in `HullList`
order. This is mechanical, not a design decision: the wire format is the one documented
in DESIGN.md section 1.1, read from `llmodel.cpp` itself, not invented here.

### 5. Upload path

`physics_shape_type` should be `PRIM` (0) rather than always `CONVEX_HULL` (2) whenever
the asset carries a physics model or decomposition - this is the one piece of the gap
analysis (DESIGN.md section 1.1) this document cannot pin to an exact line, since
`InventoryManager.UploadModelAsync`'s current body was not read while drafting this (out
of scope for the adapter itself; whoever picks this PR up should grep for where
`physics_shape_type` is actually set and confirm the one-line fix there, not assume the
shape of this document is exactly right without checking).

## Why this belongs in LibreMetaverse, not in HullForge

It is asset-format code: `BuildAsset`'s offset/size bookkeeping, the binary LLSD framing,
and `Helpers.ZCompressOSD`/`OSDParser` are all LibreMetaverse's own, and HullForge's
adapter already depends on them rather than reimplementing them (`PhysicsConvexCodec`
calls `LibreMetaverse.Helpers.ZCompressOSD` and `OSDParser.Serialize/DeserializeLLSDBinary`
directly). Landing this in LibreMetaverse means an uploader gets a correct asset in one
pass through `CreateAsset`, instead of building it once and then patching it.

## What ships today without this PR

`HullForge.LibreMetaverse.PhysicsConvexCodec.ReplaceInAsset(byte[] meshAsset, OSDMap physicsConvex)`
parses an existing asset's header, swaps (or adds) the physics_convex part, and recomputes
every part's offset - this is route 2 from DESIGN.md section 2.4, and it is not a stopgap
pending this PR: it is also how HullForge's own tests patch fixture assets, and it is the
only route available to a caller using the legacy `ModelUploader`, which has no
`ModelAssetOptions` at all. Route 1 (this document) only removes the "build the asset
twice" step for callers already on `UploadModelAsync`.
