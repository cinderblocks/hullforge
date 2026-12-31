using System;
using System.Collections.Generic;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). VoxelHull (lines 5820-6623): recursively splits a
    // voxel patch along plane cuts until each patch's convex hull is a close enough approximation,
    // building a small triangle mesh of voxel boxes at each step both to compute that hull and to
    // raycast against when searching for the best split plane.
    //
    // Deviations from the upstream layout, none of which change what split decisions a given voxel
    // set and options produce:
    //  - `GetVertexIndex`'s `(x << 20) | (y << 10) | z` dictionary key is replaced with a
    //    `(int, int, int)` tuple key - the same hand-packed-integer trap STATUS.md already flags twice
    //    (M2's edge map, M3's... no, M4's `Voxel`), and this one doubles as a 1024-per-axis ceiling this
    //    port does not need. Vertex indices are still assigned by first-seen order
    //    (`_vertices.Count` at insertion, matching upstream's `m_voxelIndexMap.size()` before insertion)
    //    so a welded mesh's vertex order is unaffected.
    //  - `m_index`/`m_voxelHullCount`, a `static` (mutable, cross-decomposition) counter upstream uses
    //    only to name debug OBJ dumps (`SaveVoxelMesh`), is dropped entirely along with that debug
    //    dump method: nothing in this port reads the id for any other purpose, and a `static` counter
    //    is exactly what DESIGN.md section 5 rule 2 forbids (a result that depends on how many
    //    decompositions already ran in this process).
    //  - The per-split convex hull is computed through `ConvexHullCore` (double precision throughout)
    //    rather than the public `HullForge.ConvexHull.Compute` (which rounds to `float`). A hull
    //    computed here is read only for its volume, to decide `IsComplete`, and then discarded unless
    //    this patch turns out to be a finished leaf - rounding it through `float` at every one of the
    //    (potentially thousands of) splits a decomposition performs would add avoidable noise right at
    //    the threshold comparison upstream's own `double` arithmetic does not have.
    //  - `SaveVoxelMesh`/`SaveOBJ`/`WriteOBJ` (debug-only dumps to disk) are not ported.

    internal enum SplitAxis
    {
        XNegative,
        XPositive,
        YNegative,
        YPositive,
        ZNegative,
        ZPositive,
    }

    /// <summary>One voxel patch in the recursive split tree: its own voxel-box mesh, the convex hull around it, and (once split) its two children.</summary>
    internal sealed class VoxelHull
    {
        private readonly DecompositionOptions _options;
        private readonly double _voxelScale;
        private readonly Vec3d _voxelAdjust;

        private readonly List<Voxel> _surfaceVoxels = new();
        private readonly List<Voxel> _newSurfaceVoxels = new();
        private readonly List<Voxel> _interiorVoxels = new();

        private readonly List<Vec3d> _vertices = new();
        private readonly List<int> _indices = new();
        private readonly Dictionary<(int, int, int), int> _voxelIndexMap = new();
        private AabbTree? _raycastMesh;

        public int Depth { get; }

        public Voxel Min { get; private set; }

        public Voxel Max { get; private set; }

        /// <summary>The convex hull around this patch's voxels, in double precision; null only when this patch has no voxels at all.</summary>
        public ConvexHullCore.Result? Hull { get; private set; }

        public double VolumeError { get; private set; }

        public double VoxelVolume { get; private set; }

        public VoxelHull? ChildA { get; private set; }

        public VoxelHull? ChildB { get; private set; }

        /// <summary>The initial hull: every surface and interior voxel of the whole volume.</summary>
        public VoxelHull(Volume volume, DecompositionOptions options)
        {
            _options = options;
            _voxelScale = volume.Scale;
            _voxelAdjust = volume.Bounds.Min - new Vec3d(_voxelScale * 0.5);
            Depth = 0;

            _surfaceVoxels.AddRange(volume.SurfaceVoxels);
            _interiorVoxels.AddRange(volume.InteriorVoxels);

            Min = new Voxel(0, 0, 0);
            Max = new Voxel(volume.DimX - 1, volume.DimY - 1, volume.DimZ - 1);

            BuildVoxelMesh();
            BuildRaycastMesh();
            ComputeConvexHull();
        }

        /// <summary>One side of a plane split of <paramref name="parent"/>.</summary>
        private VoxelHull(VoxelHull parent, SplitAxis axis, int splitLoc)
        {
            _options = parent._options;
            _voxelScale = parent._voxelScale;
            _voxelAdjust = parent._voxelAdjust;
            Depth = parent.Depth + 1;
            Min = parent.Min;
            Max = parent.Max;

            switch (axis)
            {
                case SplitAxis.XNegative: Max = new Voxel(splitLoc, Max.Y, Max.Z); break;
                case SplitAxis.XPositive: Min = new Voxel(splitLoc + 1, Min.Y, Min.Z); break;
                case SplitAxis.YNegative: Max = new Voxel(Max.X, splitLoc, Max.Z); break;
                case SplitAxis.YPositive: Min = new Voxel(Min.X, splitLoc + 1, Min.Z); break;
                case SplitAxis.ZNegative: Max = new Voxel(Max.X, Max.Y, splitLoc); break;
                case SplitAxis.ZPositive: Min = new Voxel(Min.X, Min.Y, splitLoc + 1); break;
            }

            // Parent's interior voxels that land exactly on the split plane become this patch's own
            // new surface voxels; the rest, if still within range, stay interior.
            foreach (Voxel v in parent._interiorVoxels)
            {
                if (!InRange(v))
                {
                    continue;
                }

                bool newSurface = axis switch
                {
                    SplitAxis.XNegative => v.X == splitLoc,
                    SplitAxis.XPositive => v.X == Min.X,
                    SplitAxis.YNegative => v.Y == splitLoc,
                    SplitAxis.YPositive => v.Y == Min.Y,
                    SplitAxis.ZNegative => v.Z == splitLoc,
                    SplitAxis.ZPositive => v.Z == Min.Z,
                    _ => false,
                };

                (newSurface ? _newSurfaceVoxels : _interiorVoxels).Add(v);
            }

            foreach (Voxel v in parent._surfaceVoxels)
            {
                if (InRange(v))
                {
                    _surfaceVoxels.Add(v);
                }
            }

            foreach (Voxel v in parent._newSurfaceVoxels)
            {
                if (InRange(v))
                {
                    _newSurfaceVoxels.Add(v);
                }
            }

            // The split can only shrink this patch's true extent; recompute the tight bounding region.
            Min = new Voxel(int.MaxValue, int.MaxValue, int.MaxValue);
            Max = new Voxel(0, 0, 0);
            foreach (Voxel v in _surfaceVoxels) ExpandBounds(v);
            foreach (Voxel v in _newSurfaceVoxels) ExpandBounds(v);
            foreach (Voxel v in _interiorVoxels) ExpandBounds(v);

            BuildVoxelMesh();
            BuildRaycastMesh();
            ComputeConvexHull();
        }

        /// <summary>True once this patch should stop splitting: no hull, low enough volume error, too deep, or too small on every axis.</summary>
        public bool IsComplete()
        {
            if (Hull is null)
            {
                return true;
            }

            if (VolumeError < _options.MinVolumeErrorPercent)
            {
                return true;
            }

            if (Depth > _options.MaxRecursionDepth)
            {
                return true;
            }

            int dx = Max.X - Min.X, dy = Max.Y - Min.Y, dz = Max.Z - Min.Z;
            return dx <= _options.MinEdgeLength && dy <= _options.MinEdgeLength && dz <= _options.MinEdgeLength;
        }

        public void PerformPlaneSplit()
        {
            if (IsComplete())
            {
                return;
            }

            SplitAxis axis = ComputeSplitPlane(out int splitLoc);
            switch (axis)
            {
                case SplitAxis.XNegative:
                case SplitAxis.XPositive:
                    ChildA = new VoxelHull(this, SplitAxis.XNegative, splitLoc);
                    ChildB = new VoxelHull(this, SplitAxis.XPositive, splitLoc);
                    break;
                case SplitAxis.YNegative:
                case SplitAxis.YPositive:
                    ChildA = new VoxelHull(this, SplitAxis.YNegative, splitLoc);
                    ChildB = new VoxelHull(this, SplitAxis.YPositive, splitLoc);
                    break;
                default:
                    ChildA = new VoxelHull(this, SplitAxis.ZNegative, splitLoc);
                    ChildB = new VoxelHull(this, SplitAxis.ZPositive, splitLoc);
                    break;
            }
        }

        private bool InRange(Voxel v) =>
            v.X >= Min.X && v.Y >= Min.Y && v.Z >= Min.Z && v.X <= Max.X && v.Y <= Max.Y && v.Z <= Max.Z;

        private void ExpandBounds(Voxel v)
        {
            Min = new Voxel(Math.Min(Min.X, v.X), Math.Min(Min.Y, v.Y), Math.Min(Min.Z, v.Z));
            Max = new Voxel(Math.Max(Max.X, v.X), Math.Max(Max.Y, v.Y), Math.Max(Max.Z, v.Z));
        }

        // Always the midpoint of the longest axis unless DecompositionOptions.FindBestPlane asks for
        // the greatest-concavity location instead.
        private SplitAxis ComputeSplitPlane(out int location)
        {
            int dx = Max.X - Min.X, dy = Max.Y - Min.Y, dz = Max.Z - Min.Z;

            SplitAxis axis;
            int axisIndex;
            if (dx >= dy && dx >= dz)
            {
                axis = SplitAxis.XNegative;
                location = (Max.X + 1 + Min.X) / 2;
                axisIndex = 0;
            }
            else if (dy >= dx && dy >= dz)
            {
                axis = SplitAxis.YNegative;
                location = (Max.Y + 1 + Min.Y) / 2;
                axisIndex = 1;
            }
            else
            {
                axis = SplitAxis.ZNegative;
                location = (Max.Z + 1 + Min.Z) / 2;
                axisIndex = 2;
            }

            if (_options.FindBestPlane && FindConcavity(axisIndex, out int edgeLoc))
            {
                location = edgeLoc;
            }

            return axis;
        }

        // Raycasts inward from both sides, on both planes perpendicular to `idx`, looking for the
        // position along `idx` where the surface distance changes the most - the greatest visible
        // concavity, and a better split point than the plain midpoint.
        private bool FindConcavity(int idx, out int splitLoc)
        {
            int d = (GetAxis(Max, idx) - GetAxis(Min, idx)) + 1;
            int idx1, idx2, idx3;
            switch (idx)
            {
                case 0: idx1 = 0; idx2 = 1; idx3 = 2; break;
                case 1: idx1 = 1; idx2 = 0; idx3 = 2; break;
                default: idx1 = 2; idx2 = 1; idx3 = 0; break;
            }

            var edgeError1 = new double[d];
            var edgeError2 = new double[d];

            int index1 = 0;
            for (int i0 = GetAxis(Min, idx1); i0 <= GetAxis(Max, idx1); i0++)
            {
                double errorTotal = 0;
                for (int i1 = GetAxis(Min, idx2); i1 <= GetAxis(Max, idx2); i1++)
                {
                    Voxel p1, p2;
                    switch (idx)
                    {
                        case 0: p1 = new Voxel(i0, i1, Min.Z - 2); p2 = new Voxel(i0, i1, Max.Z + 2); break;
                        case 1: p1 = new Voxel(i1, i0, Min.Z - 2); p2 = new Voxel(i1, i0, Max.Z + 2); break;
                        default: p1 = new Voxel(Min.X - 2, i1, i0); p2 = new Voxel(Max.X + 2, i1, i0); break;
                    }

                    errorTotal += Raycast(p1, p2) + Raycast(p2, p1);
                }

                edgeError1[index1++] = errorTotal;
            }

            int index2 = 0;
            for (int i0 = GetAxis(Min, idx1); i0 <= GetAxis(Max, idx1); i0++)
            {
                double errorTotal = 0;
                for (int i1 = GetAxis(Min, idx3); i1 <= GetAxis(Max, idx3); i1++)
                {
                    Voxel p1, p2;
                    switch (idx)
                    {
                        case 0: p1 = new Voxel(i0, Min.Y - 2, i1); p2 = new Voxel(i0, Max.Y + 2, i1); break;
                        case 1: p1 = new Voxel(Min.X - 2, i0, i1); p2 = new Voxel(Max.X + 2, i0, i1); break;
                        default: p1 = new Voxel(i1, Min.Y - 2, i0); p2 = new Voxel(i1, Max.Y + 2, i0); break;
                    }

                    errorTotal += Raycast(p1, p2) + Raycast(p2, p1);
                }

                edgeError2[index2++] = errorTotal;
            }

            double maxDiff = 0;
            int maxC = 0;
            for (int x = 1; x < index1; x++)
            {
                if (edgeError1[x] > 0 && edgeError1[x - 1] > 0)
                {
                    double diff = Math.Abs(edgeError1[x] - edgeError1[x - 1]);
                    if (diff > maxDiff) { maxDiff = diff; maxC = x - 1; }
                }
            }

            for (int x = 1; x < index2; x++)
            {
                if (edgeError2[x] > 0 && edgeError2[x - 1] > 0)
                {
                    double diff = Math.Abs(edgeError2[x] - edgeError2[x - 1]);
                    if (diff > maxDiff) { maxDiff = diff; maxC = x - 1; }
                }
            }

            int minAxis1 = GetAxis(Min, idx1);
            splitLoc = maxC + minAxis1;

            // Don't allow an edge split too close to either end.
            return splitLoc > minAxis1 + 4 && splitLoc < GetAxis(Max, idx1) - 4;
        }

        private static int GetAxis(Voxel v, int idx) => idx switch { 0 => v.X, 1 => v.Y, _ => v.Z };

        // Traces from p1 toward p2 against this patch's OWN voxel-box mesh (not the original source
        // mesh), returning the distance to the nearest hit or 0 on a miss.
        private double Raycast(Voxel p1, Voxel p2)
        {
            if (_raycastMesh is null)
            {
                return 0;
            }

            Vec3d from = GetPosition(p1);
            Vec3d to = GetPosition(p2);
            return _raycastMesh.TraceRay(from, to, out _, out _, out Vec3d hitLocation)
                ? (from - hitLocation).Length
                : 0;
        }

        private Vec3d GetPosition(Voxel p) => GetPoint(p.X, p.Y, p.Z, _voxelScale, _voxelAdjust);

        private static Vec3d GetPoint(int x, int y, int z, double scale, Vec3d adjust) => new Vec3d(x, y, z) * scale + adjust;

        // Built unconditionally upstream, but the only caller of `_raycastMesh` is `Raycast`, which
        // only `FindConcavity` calls, which only runs when `FindBestPlane` is on (see
        // `ComputeSplitPlane`) - so with it off (the default), building this tree for every one of a
        // decomposition's potentially thousands of voxel hulls is pure waste upstream also pays for.
        // Skipping it changes no output: measured by running the full golden comparison suite both
        // ways and confirming identical hull counts.
        private void BuildRaycastMesh()
        {
            if (_options.FindBestPlane && _indices.Count > 0)
            {
                _raycastMesh = new AabbTree(_vertices.ToArray(), _indices.ToArray());
            }
        }

        // Converts the voxel set into an indexed triangle mesh of boxes: this is what the convex hull
        // below is actually computed from (so it considers every corner of every voxel, not just voxel
        // centers), and what the raycast mesh above searches against for the best split plane.
        private void BuildVoxelMesh()
        {
            foreach (Voxel v in _surfaceVoxels) AddVoxelBox(v);
            foreach (Voxel v in _newSurfaceVoxels) AddVoxelBox(v);
        }

        private void AddVoxelBox(Voxel v)
        {
            var bmax = new Voxel(v.X + 1, v.Y + 1, v.Z + 1);
            Voxel[] box =
            {
                new(v.X, v.Y, v.Z), new(bmax.X, v.Y, v.Z), new(bmax.X, bmax.Y, v.Z), new(v.X, bmax.Y, v.Z),
                new(v.X, v.Y, bmax.Z), new(bmax.X, v.Y, bmax.Z), new(bmax.X, bmax.Y, bmax.Z), new(v.X, bmax.Y, bmax.Z),
            };

            AddTri(box, 2, 1, 0); AddTri(box, 3, 2, 0);
            AddTri(box, 7, 2, 3); AddTri(box, 7, 6, 2);
            AddTri(box, 5, 1, 2); AddTri(box, 5, 2, 6);
            AddTri(box, 5, 4, 1); AddTri(box, 4, 0, 1);
            AddTri(box, 4, 6, 7); AddTri(box, 4, 5, 6);
            AddTri(box, 4, 7, 0); AddTri(box, 7, 3, 0);
        }

        private void AddTri(Voxel[] box, int i1, int i2, int i3) => AddTriangle(box[i1], box[i2], box[i3]);

        private void AddTriangle(Voxel p1, Voxel p2, Voxel p3)
        {
            _indices.Add(GetVertexIndex(p1));
            _indices.Add(GetVertexIndex(p2));
            _indices.Add(GetVertexIndex(p3));
        }

        private int GetVertexIndex(Voxel p)
        {
            (int, int, int) key = (p.X, p.Y, p.Z);
            if (_voxelIndexMap.TryGetValue(key, out int existing))
            {
                return existing;
            }

            int index = _vertices.Count;
            _voxelIndexMap[key] = index;
            _vertices.Add(GetPoint(p.X, p.Y, p.Z, _voxelScale, _voxelAdjust));
            return index;
        }

        private void ComputeConvexHull()
        {
            Hull = _vertices.Count > 0 && ConvexHullCore.TryCompute(_vertices.ToArray(), int.MaxValue, out ConvexHullCore.Result core)
                ? core
                : null;

            double singleVoxelVolume = _voxelScale * _voxelScale * _voxelScale;
            int voxelCount = _interiorVoxels.Count + _newSurfaceVoxels.Count + _surfaceVoxels.Count;
            VoxelVolume = singleVoxelVolume * voxelCount;

            double hullVolume = Hull?.Volume ?? 0;
            double diff = Math.Abs(hullVolume - VoxelVolume);
            VolumeError = (diff * 100.0) / VoxelVolume;
        }
    }
}
