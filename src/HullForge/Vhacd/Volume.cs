using System;
using System.Collections.Generic;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). The voxelizer, lines 4895-5550: triangle-box overlap
    // (Volume::Voxelize's inner loop), the three FillMode behaviours (flood fill, surface only,
    // raycast fill), and the grid-dimension formula.
    //
    // Deviations from the upstream layout, none of which change the voxel grid a given input and
    // resolution produce:
    //  - `std::pow(resolution, 0.33)` is replaced by <see cref="PowFraction"/>, a square-root-only
    //    exponentiation (see its own header comment) per DESIGN.md section 5 rule 1: upstream's own
    //    `pow` is one of the two things DESIGN.md section 1.4 calls out as not deterministic across
    //    platforms or compilers, which is exactly why it is not ported as-is.
    //  - `Voxel` is ported as three plain `int`s rather than upstream's one `uint32_t` with 10 bits
    //    packed per axis. That packing caps each axis at 1024 voxels purely to shrink
    //    `std::vector<Voxel>`'s element size; nothing in the files ported so far reads the packed
    //    address as a key or for ordering (the trap STATUS.md already flags twice - a hand-packed
    //    integer used as a `Dictionary`/`HashSet` key - doesn't apply here since nothing hashes a
    //    `Voxel`), so there is no behaviour to preserve by keeping the cap. Watch for this if a later
    //    milestone's `VoxelHull`/merge code turns out to rely on the packed form for anything beyond
    //    memory size.
    //  - `WalkForward`/`WalkBackward` use C# `int`, matching upstream's deliberate `int64_t` (not
    //    `size_t`) choice: `WalkBackward(k - 1, 0, ...)` must be able to pass -1 so that `-1 >= 0`
    //    stops the walk at the grid's low edge. The three nested loop indices in
    //    `FillOutsideSurface`/`MarkOutsideSurface`/etc. are `int`, not `uint`, for the same reason.
    //  - `DecompositionOptions.Resolution` has no literal upper bound in V-HACD (a C++ `size_t`); this
    //    port caps it (see that type) well below the point where the per-axis voxel count could
    //    overflow a .NET array index or allocate an unreasonable amount of memory.

    /// <summary>How one voxel relates to the voxelized mesh's surface.</summary>
    internal enum VoxelValue : byte
    {
        Undefined,
        OutsideToWalk,
        Outside,
        Inside,
        OnSurface,
    }

    /// <summary>The integer coordinate of one voxel in the grid.</summary>
    internal readonly struct Voxel
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Z;

        public Voxel(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>
    /// Voxelizes a triangle mesh into a regular grid and classifies every voxel as on the surface,
    /// inside, or outside, per <see cref="FillMode"/>.
    /// </summary>
    internal sealed class Volume
    {
        private Bounds3d _bounds;
        private double _scale = 1.0;
        private int _dimX, _dimY, _dimZ;
        private VoxelValue[] _data = Array.Empty<VoxelValue>();
        private readonly List<Voxel> _surfaceVoxels = new();
        private List<Voxel>? _interiorVoxels;

        public Bounds3d Bounds => _bounds;

        public double Scale => _scale;

        public int DimX => _dimX;

        public int DimY => _dimY;

        public int DimZ => _dimZ;

        public int SurfaceVoxelCount => _surfaceVoxels.Count;

        public int InteriorVoxelCount => _interiorVoxels?.Count ?? 0;

        public IReadOnlyList<Voxel> SurfaceVoxels => _surfaceVoxels;

        public IReadOnlyList<Voxel> InteriorVoxels => (IReadOnlyList<Voxel>?)_interiorVoxels ?? Array.Empty<Voxel>();

        public void Voxelize(ReadOnlySpan<Vec3d> points, ReadOnlySpan<int> indices, int resolution, FillMode fillMode, AabbTree? aabbTree)
        {
            if (points.Length == 0)
            {
                return;
            }

            int dim = GridDimension(resolution);

            _bounds = Bounds3d.FromPoints(points);
            Vec3d size = _bounds.GetSize();
            double r;
            // Equal comparison matters here (not just >) so that a tie between the two largest axes
            // always resolves to the same one regardless of floating-point noise elsewhere, matching
            // upstream's own tie-break (it compares d[0] against d[1] and d[2] with >=, in that order).
            if (size.X >= size.Y && size.X >= size.Z)
            {
                r = size.X;
                _dimX = dim;
                _dimY = 2 + (int)(dim * size.Y / size.X);
                _dimZ = 2 + (int)(dim * size.Z / size.X);
            }
            else if (size.Y >= size.X && size.Y >= size.Z)
            {
                r = size.Y;
                _dimY = dim;
                _dimX = 2 + (int)(dim * size.X / size.Y);
                _dimZ = 2 + (int)(dim * size.Z / size.Y);
            }
            else
            {
                r = size.Z;
                _dimZ = dim;
                _dimX = 2 + (int)(dim * size.X / size.Z);
                _dimY = 2 + (int)(dim * size.Y / size.Z);
            }

            _scale = r / (dim - 1);
            double invScale = (dim - 1) / r;

            _data = new VoxelValue[_dimX * _dimY * _dimZ];
            _surfaceVoxels.Clear();
            _interiorVoxels = null;

            int triangleCount = indices.Length / 3;
            var p = new Vec3d[3];
            var boxHalfSize = new Vec3d(0.5);

            for (int t = 0; t < triangleCount; t++)
            {
                int i0 = 0, j0 = 0, k0 = 0, i1 = 0, j1 = 0, k1 = 0;
                for (int c = 0; c < 3; c++)
                {
                    Vec3d pt = points[indices[t * 3 + c]];
                    p[c] = (pt - _bounds.Min) * invScale;

                    int i = (int)(p[c].X + 0.5);
                    int j = (int)(p[c].Y + 0.5);
                    int k = (int)(p[c].Z + 0.5);

                    if (c == 0)
                    {
                        i0 = i1 = i;
                        j0 = j1 = j;
                        k0 = k1 = k;
                    }
                    else
                    {
                        i0 = Math.Min(i0, i);
                        j0 = Math.Min(j0, j);
                        k0 = Math.Min(k0, k);
                        i1 = Math.Max(i1, i);
                        j1 = Math.Max(j1, j);
                        k1 = Math.Max(k1, k);
                    }
                }

                if (i0 > 0) i0--;
                if (j0 > 0) j0--;
                if (k0 > 0) k0--;
                if (i1 < _dimX) i1++;
                if (j1 < _dimY) j1++;
                if (k1 < _dimZ) k1++;

                for (int i = i0; i < i1; i++)
                {
                    for (int j = j0; j < j1; j++)
                    {
                        for (int k = k0; k < k1; k++)
                        {
                            var boxCenter = new Vec3d(i, j, k);
                            bool overlaps = TriBoxOverlap(boxCenter, boxHalfSize, p[0], p[1], p[2]);
                            ref VoxelValue value = ref GetVoxelRef(i, j, k);
                            if (overlaps && value == VoxelValue.Undefined)
                            {
                                value = VoxelValue.OnSurface;
                                _surfaceVoxels.Add(new Voxel(i, j, k));
                            }
                        }
                    }
                }
            }

            switch (fillMode)
            {
                case FillMode.SurfaceOnly:
                    for (int idx = 0; idx < _data.Length; idx++)
                    {
                        if (_data[idx] != VoxelValue.OnSurface)
                        {
                            _data[idx] = VoxelValue.Outside;
                        }
                    }

                    break;

                case FillMode.FloodFill:
                    MarkOutsideSurface(0, 0, 0, _dimX, _dimY, 1);
                    MarkOutsideSurface(0, 0, _dimZ - 1, _dimX, _dimY, _dimZ);
                    MarkOutsideSurface(0, 0, 0, _dimX, 1, _dimZ);
                    MarkOutsideSurface(0, _dimY - 1, 0, _dimX, _dimY, _dimZ);
                    MarkOutsideSurface(0, 0, 0, 1, _dimY, _dimZ);
                    MarkOutsideSurface(_dimX - 1, 0, 0, _dimX, _dimY, _dimZ);
                    FillOutsideSurface();
                    FillInsideSurface();
                    break;

                case FillMode.Raycast:
                    if (aabbTree is null)
                    {
                        throw new ArgumentNullException(nameof(aabbTree), $"{nameof(FillMode)}.{nameof(FillMode.Raycast)} requires an {nameof(AabbTree)}.");
                    }

                    RaycastFill(aabbTree);
                    break;
            }
        }

        public void RaycastFill(AabbTree aabbTree)
        {
            var temp = new List<Voxel>();
            Span<Vec3d> directions = stackalloc Vec3d[6]
            {
                new Vec3d(1, 0, 0), new Vec3d(-1, 0, 0),
                new Vec3d(0, 1, 0), new Vec3d(0, -1, 0),
                new Vec3d(0, 0, 1), new Vec3d(0, 0, -1),
            };

            for (int i = 0; i < _dimX; i++)
            {
                for (int j = 0; j < _dimY; j++)
                {
                    for (int k = 0; k < _dimZ; k++)
                    {
                        ref VoxelValue voxel = ref GetVoxelRef(i, j, k);
                        if (voxel == VoxelValue.OnSurface)
                        {
                            continue;
                        }

                        Vec3d start = new Vec3d(i, j, k) * _scale + _bounds.Min;

                        uint insideCount = 0, outsideCount = 0;
                        for (int r = 0; r < 6; r++)
                        {
                            aabbTree.TraceRay(start, directions[r], ref insideCount, ref outsideCount);
                            if (outsideCount != 0 || insideCount >= 3)
                            {
                                break;
                            }
                        }

                        if (outsideCount == 0 && insideCount >= 3)
                        {
                            voxel = VoxelValue.Inside;
                            temp.Add(new Voxel(i, j, k));
                        }
                        else
                        {
                            voxel = VoxelValue.Outside;
                        }
                    }
                }
            }

            _interiorVoxels = temp.Count > 0 ? temp : null;
        }

        public VoxelValue GetVoxel(int i, int j, int k) => _data[k + j * _dimZ + i * _dimY * _dimZ];

        private ref VoxelValue GetVoxelRef(int i, int j, int k) => ref _data[k + j * _dimZ + i * _dimY * _dimZ];

        private void MarkOutsideSurface(int i0, int j0, int k0, int i1, int j1, int k1)
        {
            for (int i = i0; i < i1; i++)
            {
                for (int j = j0; j < j1; j++)
                {
                    for (int k = k0; k < k1; k++)
                    {
                        ref VoxelValue v = ref GetVoxelRef(i, j, k);
                        if (v == VoxelValue.Undefined)
                        {
                            v = VoxelValue.OutsideToWalk;
                        }
                    }
                }
            }
        }

        // Memory-order sweeps until nothing changes, rather than a FIFO breadth-first walk: far fewer
        // cache misses in practice for the voxel-grid sizes this library targets, same as upstream's
        // own reasoning (see VHACD.h's comment on this function).
        private void FillOutsideSurface()
        {
            int walked;
            do
            {
                walked = 0;
                for (int i = 0; i < _dimX; i++)
                {
                    for (int j = 0; j < _dimY; j++)
                    {
                        for (int k = 0; k < _dimZ; k++)
                        {
                            ref VoxelValue voxel = ref GetVoxelRef(i, j, k);
                            if (voxel != VoxelValue.OutsideToWalk)
                            {
                                continue;
                            }

                            walked++;
                            voxel = VoxelValue.Outside;

                            WalkAxis(i, j, k, 0, 1);
                            WalkAxis(i, j, k, 0, -1);
                            WalkAxis(i, j, k, 1, 1);
                            WalkAxis(i, j, k, 1, -1);
                            WalkAxis(i, j, k, 2, 1);
                            WalkAxis(i, j, k, 2, -1);
                        }
                    }
                }
            }
            while (walked != 0);
        }

        // Upstream's WalkForward/WalkBackward, combined into one direction-agnostic walk along one
        // axis from one voxel. `step` must stay a signed int: walking backward from index 0 computes
        // -1, and the loop condition below (0 <= index < dimension) is what upstream's int64_t bound
        // check (`i >= end`, with end == -1) relies on to stop exactly at the grid edge.
        private const int WalkDistance = 64;

        private void WalkAxis(int i, int j, int k, int axis, int step)
        {
            int dimension = axis == 0 ? _dimX : axis == 1 ? _dimY : _dimZ;
            int start = (axis == 0 ? i : axis == 1 ? j : k) + step;

            for (int n = 0, index = start; n < WalkDistance && index >= 0 && index < dimension; n++, index += step)
            {
                int ii = axis == 0 ? index : i;
                int jj = axis == 1 ? index : j;
                int kk = axis == 2 ? index : k;

                ref VoxelValue voxel = ref GetVoxelRef(ii, jj, kk);
                if (voxel != VoxelValue.Undefined)
                {
                    break;
                }

                voxel = VoxelValue.OutsideToWalk;
            }
        }

        private void FillInsideSurface()
        {
            var temp = new List<Voxel>();
            for (int i = 0; i < _dimX; i++)
            {
                for (int j = 0; j < _dimY; j++)
                {
                    for (int k = 0; k < _dimZ; k++)
                    {
                        ref VoxelValue v = ref GetVoxelRef(i, j, k);
                        if (v == VoxelValue.Undefined)
                        {
                            v = VoxelValue.Inside;
                            temp.Add(new Voxel(i, j, k));
                        }
                    }
                }
            }

            if (temp.Count > 0)
            {
                _interiorVoxels = temp;
            }
        }

        // dim = max(32, 1.5 * resolution^0.33): the grid cell count along the voxel grid's longest
        // axis. See the file header for why resolution^0.33 does not call Math.Pow.
        private static int GridDimension(int resolution)
        {
            double a = PowFraction(resolution, 0.33);
            return Math.Max(32, (int)(a * 1.5));
        }

        // x^exponent for x > 0 and 0 < exponent < 1, built only from +, -, *, / and Math.Sqrt (DESIGN.md
        // section 5 rule 1 bans Math.Pow from anything that influences output, since it is not
        // guaranteed to round the same way on every platform the way Math.Sqrt is).
        //
        // Standard square-root exponentiation: repeatedly square-rooting x gives x^(2^-1), x^(2^-2),
        // x^(2^-3), ...; multiplying together the terms whose bit is set in the binary expansion of
        // `exponent` reconstructs x^exponent to the depth this loop runs. 60 iterations resolves a
        // double's full 52-bit mantissa with headroom, and each step only takes a square root (never
        // raises to a large power), so this never overflows regardless of how large x is.
        //
        // This is a deliberately different computation from upstream's `pow`, not merely a portable
        // version of the same one: DESIGN.md section 1.4 names `std::pow` here as one of two things
        // that are not deterministic across platforms or compilers in the native code, so there is no
        // single "native value" this needs to reproduce bit for bit - only that HullForge itself
        // produce the same grid dimension on every platform it targets, which it does (verified against
        // Math.Pow for the six Second Life voxel-resolution presets: agrees to 13+ significant digits,
        // and the post-truncation grid dimension matches exactly for all six).
        private static double PowFraction(double x, double exponent)
        {
            const int MaxIterations = 60;
            double result = 1.0;
            double root = x;
            double remaining = exponent;
            double bitValue = 0.5;

            for (int i = 0; i < MaxIterations && remaining > 0.0; i++)
            {
                root = Math.Sqrt(root);
                if (remaining >= bitValue)
                {
                    result *= root;
                    remaining -= bitValue;
                }

                bitValue *= 0.5;
            }

            return result;
        }

        // Computes Dot(normal, vmin) and Dot(normal, vmax) directly (upstream builds the two vectors
        // first and dots them afterwards; summing per axis as we go is equivalent and avoids needing
        // a mutable Vec3d).
        private static bool PlaneBoxOverlap(Vec3d normal, Vec3d vert, Vec3d maxBox)
        {
            double minDot = 0.0, maxDot = 0.0;
            for (int q = 0; q < 3; q++)
            {
                double v = vert[q];
                double n = normal[q];
                double lo, hi;
                if (n > 0.0)
                {
                    lo = -maxBox[q] - v;
                    hi = maxBox[q] - v;
                }
                else
                {
                    lo = maxBox[q] - v;
                    hi = -maxBox[q] - v;
                }

                minDot += n * lo;
                maxDot += n * hi;
            }

            if (minDot > 0.0)
            {
                return false;
            }

            return maxDot >= 0.0;
        }

        private static bool AxisTest(double a, double b, double fa, double fb, double v0, double v1, double v2, double v3, double boxHalfSize1, double boxHalfSize2)
        {
            double p0 = a * v0 + b * v1;
            double p1 = a * v2 + b * v3;

            double min = Math.Min(p0, p1);
            double max = Math.Max(p0, p1);

            double rad = fa * boxHalfSize1 + fb * boxHalfSize2;
            return !(min > rad || max < -rad);
        }

        // Separating-axis triangle/box overlap test (Akenine-Moller).
        private static bool TriBoxOverlap(Vec3d boxCenter, Vec3d boxHalfSize, Vec3d triVer0, Vec3d triVer1, Vec3d triVer2)
        {
            Vec3d v0 = triVer0 - boxCenter;
            Vec3d v1 = triVer1 - boxCenter;
            Vec3d v2 = triVer2 - boxCenter;
            Vec3d e0 = v1 - v0;
            Vec3d e1 = v2 - v1;
            Vec3d e2 = v0 - v2;

            double fex = Math.Abs(e0.X), fey = Math.Abs(e0.Y), fez = Math.Abs(e0.Z);
            if (!AxisTest(e0.Z, -e0.Y, fez, fey, v0.Y, v0.Z, v2.Y, v2.Z, boxHalfSize.Y, boxHalfSize.Z)) return false;
            if (!AxisTest(-e0.Z, e0.X, fez, fex, v0.X, v0.Z, v2.X, v2.Z, boxHalfSize.X, boxHalfSize.Z)) return false;
            if (!AxisTest(e0.Y, -e0.X, fey, fex, v1.X, v1.Y, v2.X, v2.Y, boxHalfSize.X, boxHalfSize.Y)) return false;

            fex = Math.Abs(e1.X); fey = Math.Abs(e1.Y); fez = Math.Abs(e1.Z);
            if (!AxisTest(e1.Z, -e1.Y, fez, fey, v0.Y, v0.Z, v2.Y, v2.Z, boxHalfSize.Y, boxHalfSize.Z)) return false;
            if (!AxisTest(-e1.Z, e1.X, fez, fex, v0.X, v0.Z, v2.X, v2.Z, boxHalfSize.X, boxHalfSize.Z)) return false;
            if (!AxisTest(e1.Y, -e1.X, fey, fex, v0.X, v0.Y, v1.X, v1.Y, boxHalfSize.X, boxHalfSize.Z)) return false;

            fex = Math.Abs(e2.X); fey = Math.Abs(e2.Y); fez = Math.Abs(e2.Z);
            if (!AxisTest(e2.Z, -e2.Y, fez, fey, v0.Y, v0.Z, v1.Y, v1.Z, boxHalfSize.Y, boxHalfSize.Z)) return false;
            if (!AxisTest(-e2.Z, e2.X, fez, fex, v0.X, v0.Z, v1.X, v1.Z, boxHalfSize.X, boxHalfSize.Z)) return false;
            if (!AxisTest(e2.Y, -e2.X, fey, fex, v1.X, v1.Y, v2.X, v2.Y, boxHalfSize.X, boxHalfSize.Y)) return false;

            if (Math.Min(v0.X, Math.Min(v1.X, v2.X)) > boxHalfSize.X || Math.Max(v0.X, Math.Max(v1.X, v2.X)) < -boxHalfSize.X) return false;
            if (Math.Min(v0.Y, Math.Min(v1.Y, v2.Y)) > boxHalfSize.Y || Math.Max(v0.Y, Math.Max(v1.Y, v2.Y)) < -boxHalfSize.Y) return false;
            if (Math.Min(v0.Z, Math.Min(v1.Z, v2.Z)) > boxHalfSize.Z || Math.Max(v0.Z, Math.Max(v1.Z, v2.Z)) < -boxHalfSize.Z) return false;

            Vec3d normal = Vec3d.Cross(e0, e1);
            return PlaneBoxOverlap(normal, v0, boxHalfSize);
        }
    }
}
