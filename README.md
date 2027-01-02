```
██╗  ██╗██╗   ██╗██╗     ██╗     ███████╗ ██████╗ ██████╗  ██████╗ ███████╗
██║  ██║██║   ██║██║     ██║     ██╔════╝██╔═══██╗██╔══██╗██╔════╝ ██╔════╝
███████║██║   ██║██║     ██║     █████╗  ██║   ██║██████╔╝██║  ███╗█████╗
██╔══██║██║   ██║██║     ██║     ██╔══╝  ██║   ██║██╔══██╗██║   ██║██╔══╝
██║  ██║╚██████╔╝███████╗███████╗██║     ╚██████╔╝██║  ██║╚██████╔╝███████╗
╚═╝  ╚═╝ ╚═════╝ ╚══════╝╚══════╝╚═╝      ╚═════╝ ╚═╝  ╚═╝ ╚═════╝ ╚══════╝
```

Approximate convex decomposition for triangle meshes, in pure managed C#.

HullForge turns a triangle mesh into a set of convex hulls that approximate
its shape, the technique physics engines use for collision when the exact
mesh is too expensive to simulate. The decomposer is a managed port of
[V-HACD 4.1](https://github.com/kmammou/v-hacd); there are no native
binaries in the core package.

HullForge's first use is reproducing what the Second Life mesh uploader
does for physics shapes, for [LibreMetaverse](https://github.com/cinderblocks/libremetaverse)
and [Radegast](https://github.com/cinderblocks/radegast). It has no
Second Life dependency of its own: the core package takes a generic
triangle mesh and returns generic convex hulls.

## Packages

| Package | For |
|---|---|
| [`HullForge`](https://www.nuget.org/packages/HullForge) | The decomposer. Generic meshes in, convex hulls out. No Second Life or other engine-specific dependency. |
| [`HullForge.LibreMetaverse`](https://www.nuget.org/packages/HullForge.LibreMetaverse) | Builds the `physics_convex` block the Second Life and OpenSimulator grids expect, including the base hull, hull-count and vertex limits, and the quantized encoding. Depends on `HullForge` and `LibreMetaverse.Assets`. |
| [`HullForge.Cli`](https://www.nuget.org/packages/HullForge.Cli) | A `dotnet tool` (`hullforge`) that decomposes an OBJ or glTF file from the command line and reports hull counts, vertex counts and volume error. |

## Status

HullForge is under active development. The core `HullForge` package's
decomposer, the `HullForge.LibreMetaverse` Second Life/OpenSimulator
adapter, and the `hullforge` CLI all work end to end. See
[`docs/DESIGN.md`](docs/DESIGN.md) for the design and milestone plan and
[`docs/STATUS.md`](docs/STATUS.md) for current progress.

## Install

```powershell
dotnet add package HullForge
```

## Usage

```csharp
using HullForge;

var mesh = TriangleMesh.FromInterleaved(positions, indices);
var result = ConvexDecomposition.Decompose(mesh);

foreach (var hull in result.Hulls)
{
    // hull.Vertices, hull.Indices, hull.Volume
}
```

A complete, runnable version of this (against a literal mesh instead of the
`positions`/`indices` above) is in
[`samples/HullForge.Samples`](samples/HullForge.Samples).

## Performance

HullForge is not yet allocation-tuned: decomposing a ~65k-vertex mesh at
the Second Life viewer's Normal (400,000 voxel) resolution allocates on the
order of 3-4 GB of managed memory and triggers multiple full GCs in a
single call. Simple meshes are cheap (a box allocates well under 200 MB),
but a caller decomposing many large meshes in a tight loop should expect
real GC pressure today. See [`docs/BENCHMARKS.md`](docs/BENCHMARKS.md) for
the full results table and machine description.

## License

BSD-3-Clause. See [LICENSE.txt](LICENSE.txt). Third-party notices for the
ported V-HACD code are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
