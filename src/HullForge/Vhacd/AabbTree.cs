using System;
using System.Collections.Generic;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). BoundsAABB (lines 252-280) and AABBTree
    // (lines 4223-4893): a median-split AABB tree over a mesh's triangles, used for ray casts
    // (Volume.RaycastFill's interior classification) and nearest-point queries (shrink wrap, M5).
    //
    // Deviations from the upstream layout, none of which change what the tree reports for a given
    // input:
    //  - `FaceSorter::operator()` breaks ties on face index, so it is a strict total order: a full
    //    sort of a face range produces the same left/right partition membership at every recursion
    //    level as upstream's `std::nth_element` (nth_element only needs a partial order; a total
    //    order makes a full sort equally correct, just doing more work). Ported as `Array.Sort` with
    //    an equivalent comparer. Only the intra-leaf order of exactly-tied centroids could differ,
    //    which affects neither the tree shape nor any face's bounds.
    //  - `PartitionSAH`, an alternate partition upstream's own `BuildRecursive` never calls (the call
    //    is commented out; only `PartitionMedian` runs), is not ported - same precedent as
    //    `JerezConvexHull.BuildTreeNew`. `BoundsAABB.SurfaceArea`, which only `PartitionSAH` used, is
    //    not ported either; nothing in this file, `Volume.cs`, or `Merge.cs` calls it.
    //  - Leaf nodes reference a contiguous `(FaceOffset, FaceCount)` slice of one shared face-index
    //    array instead of upstream's raw pointer into the array `PartitionMedian` reorders in place;
    //    `FaceCount > 0` replaces the `union { m_children; m_numFaces; }` + null-faces-pointer
    //    discriminator. Safe because every branch in `BuildRecursive` only recurses into a side with
    //    at least one face (the leaf threshold is 6, so a branch only happens for 7+ faces, and
    //    `count / 2` and the remainder are both >= 3 there); the empty-mesh case that could otherwise
    //    produce a zero-face "leaf" is rejected by the constructor instead.
    //  - `t`'s "nothing hit yet" sentinel is `double.PositiveInfinity` rather than upstream's
    //    `FLT_MAX`; both just need to be larger than any real hit distance. Upstream's
    //    `IntersectRayAABB` also leaves its output `t` untouched on a failing path, relying on the
    //    caller's own `FLT_MAX` pre-initialization; C# requires every `out` parameter assigned on
    //    every path, so this port assigns the same sentinel explicitly instead.
    //  - `BoundsAABB.Intersects`/`Union`/`Inflate`/`Volume()` are ported on `Bounds3d` for `Merge.cs`'s
    //    `DoFastCost` (M6): an inflated-box overlap test that lets the merge cost matrix skip building
    //    an actual combined hull for most pairs. Literal transcriptions; `Inflate`'s `ratio` scales the
    //    box's own diagonal length, not its half-size, matching upstream exactly.
    //  - `IntersectRayTriTwoSided` returns `sign = -d` rather than upstream's `sign = d`; see that
    //    method's own deviation note for why (it is the only thing in this file that is not a literal
    //    transcription of VHACD.h, and deliberately touches nothing else: t, u, v, w and hit/no-hit
    //    are all upstream's formula exactly).

    /// <summary>A double-precision axis-aligned box: just enough of upstream's BoundsAABB for the AABB tree and voxelizer to call.</summary>
    internal readonly struct Bounds3d
    {
        public readonly Vec3d Min;
        public readonly Vec3d Max;

        public Bounds3d(Vec3d min, Vec3d max)
        {
            Min = min;
            Max = max;
        }

        public static Bounds3d FromPoints(ReadOnlySpan<Vec3d> points)
        {
            Vec3d min = points[0];
            Vec3d max = points[0];
            for (int i = 1; i < points.Length; i++)
            {
                min = Vec3d.CWiseMin(min, points[i]);
                max = Vec3d.CWiseMax(max, points[i]);
            }

            return new Bounds3d(min, max);
        }

        public Vec3d GetSize() => Max - Min;

        public Vec3d GetCenter() => (Min + Max) * 0.5;

        public Vec3d ClosestPoint(Vec3d p) => Vec3d.CWiseMin(Vec3d.CWiseMax(p, Min), Max);

        public Bounds3d Union(Bounds3d b) => new(Vec3d.CWiseMin(Min, b.Min), Vec3d.CWiseMax(Max, b.Max));

        public bool Intersects(Bounds3d b) =>
            Min.X <= b.Max.X && b.Min.X <= Max.X &&
            Min.Y <= b.Max.Y && b.Min.Y <= Max.Y &&
            Min.Z <= b.Max.Z && b.Min.Z <= Max.Z;

        public double Volume()
        {
            Vec3d d = Max - Min;
            return d.X * d.Y * d.Z;
        }

        public Bounds3d Inflate(double ratio)
        {
            double inflate = (Min - Max).Length * 0.5 * ratio;
            var delta = new Vec3d(inflate);
            return new Bounds3d(Min - delta, Max + delta);
        }
    }

    /// <summary>
    /// A median-split AABB tree over an indexed triangle mesh. Supports ray casts and nearest-point-
    /// on-surface queries. The vertices and indices passed to the constructor are copied; the tree
    /// holds no reference to the caller's arrays afterwards.
    /// </summary>
    internal sealed class AabbTree
    {
        private const int MaxFacesPerLeaf = 6;

        private struct Node
        {
            public int Children;  // index of the left child; the right child is Children + 1. Meaningless when FaceCount > 0.
            public int FaceOffset;
            public int FaceCount; // > 0 for a leaf; 0 for an internal node.
            public Bounds3d Extents;
        }

        private readonly Vec3d[] _vertices;
        private readonly int[] _indices;
        private readonly int[] _faces;
        private readonly List<Node> _nodes = new();

        public AabbTree(ReadOnlySpan<Vec3d> vertices, ReadOnlySpan<int> indices)
        {
            if (indices.Length % 3 != 0)
            {
                throw new ArgumentException("Triangle index count must be a multiple of 3.", nameof(indices));
            }

            int triangleCount = indices.Length / 3;
            if (triangleCount == 0)
            {
                throw new ArgumentException("At least one triangle is required.", nameof(indices));
            }

            _vertices = vertices.ToArray();
            _indices = indices.ToArray();
            _faces = new int[triangleCount];
            for (int i = 0; i < triangleCount; i++)
            {
                _faces[i] = i;
            }

            _nodes.Add(default);
            BuildRecursive(0, 0, triangleCount);
        }

        public Vec3d GetCenter() => _nodes[0].Extents.GetCenter();

        public Vec3d GetMinExtents() => _nodes[0].Extents.Min;

        public Vec3d GetMaxExtents() => _nodes[0].Extents.Max;

        /// <summary>Traces the segment from <paramref name="start"/> to <paramref name="to"/>; true only if the nearest hit is no further away than the segment itself.</summary>
        public bool TraceRay(Vec3d start, Vec3d to, out double outT, out double faceSign, out Vec3d hitLocation)
        {
            Vec3d segment = to - start;
            double distance = segment.Length;
            Vec3d dir = distance > 0 ? segment / distance : segment;

            bool hit = TraceRay(start, dir, out outT, out _, out _, out _, out faceSign, out _);
            hitLocation = hit ? start + dir * outT : default;
            if (hit && outT > distance)
            {
                hit = false;
            }

            return hit;
        }

        /// <summary>Casts one ray and, on a hit, adds to <paramref name="insideCount"/> or <paramref name="outsideCount"/> depending on which side of the hit face the ray struck.</summary>
        public bool TraceRay(Vec3d start, Vec3d dir, ref uint insideCount, ref uint outsideCount)
        {
            bool hit = TraceRay(start, dir, out _, out _, out _, out _, out double faceSign, out _);
            if (hit)
            {
                if (faceSign >= 0)
                {
                    insideCount++;
                }
                else
                {
                    outsideCount++;
                }
            }

            return hit;
        }

        public bool TraceRay(Vec3d start, Vec3d dir, out double outT, out double u, out double v, out double w, out double faceSign, out int faceIndex)
        {
            outT = double.PositiveInfinity;
            u = v = w = faceSign = 0.0;
            faceIndex = -1;
            TraceRecursive(0, start, dir, ref outT, ref u, ref v, ref w, ref faceSign, ref faceIndex);
            return outT != double.PositiveInfinity;
        }

        public bool GetClosestPointWithinDistance(Vec3d point, double maxDistance, out Vec3d closestPoint)
        {
            return GetClosestPointWithinDistance(point, maxDistance, out _, out _, out _, out _, out closestPoint);
        }

        public bool GetClosestPointWithinDistance(Vec3d point, double maxDistance, out double distance, out double v, out double w, out int faceIndex, out Vec3d closestPoint)
        {
            double distSq = maxDistance * maxDistance;
            v = w = 0.0;
            faceIndex = -1;
            closestPoint = default;
            GetClosestPointWithinDistanceSqRecursive(0, point, ref distSq, ref v, ref w, ref faceIndex, ref closestPoint);
            distance = Math.Sqrt(distSq);
            return faceIndex >= 0;
        }

        private void BuildRecursive(int nodeIndex, int faceOffset, int faceCount)
        {
            Bounds3d extents = CalculateFaceBounds(faceOffset, faceCount);

            if (faceCount <= MaxFacesPerLeaf)
            {
                _nodes[nodeIndex] = new Node { FaceOffset = faceOffset, FaceCount = faceCount, Extents = extents };
                return;
            }

            int leftCount = PartitionMedian(extents, faceOffset, faceCount);
            int rightCount = faceCount - leftCount;

            int leftIndex = _nodes.Count;
            _nodes.Add(default);
            _nodes.Add(default);
            _nodes[nodeIndex] = new Node { Children = leftIndex, FaceCount = 0, Extents = extents };

            BuildRecursive(leftIndex, faceOffset, leftCount);
            BuildRecursive(leftIndex + 1, faceOffset + leftCount, rightCount);
        }

        /// <summary>Sorts faces[offset..offset+count) by centroid on the box's longest axis and returns the left-side count (count / 2).</summary>
        private int PartitionMedian(Bounds3d extents, int offset, int count)
        {
            int axis = extents.GetSize().LongestAxis();
            Array.Sort(_faces, offset, count, new FaceCentroidComparer(_vertices, _indices, axis));
            return count / 2;
        }

        private Bounds3d CalculateFaceBounds(int offset, int count)
        {
            Vec3d min = default, max = default;
            for (int i = 0; i < count; i++)
            {
                int face = _faces[offset + i];
                Vec3d a = _vertices[_indices[face * 3]];
                Vec3d b = _vertices[_indices[face * 3 + 1]];
                Vec3d c = _vertices[_indices[face * 3 + 2]];

                if (i == 0)
                {
                    min = max = a;
                }
                else
                {
                    min = Vec3d.CWiseMin(min, a);
                    max = Vec3d.CWiseMax(max, a);
                }

                min = Vec3d.CWiseMin(Vec3d.CWiseMin(min, b), c);
                max = Vec3d.CWiseMax(Vec3d.CWiseMax(max, b), c);
            }

            return new Bounds3d(min, max);
        }

        private void TraceRecursive(int nodeIndex, Vec3d start, Vec3d dir, ref double outT, ref double outU, ref double outV, ref double outW, ref double faceSign, ref int faceIndex)
        {
            Node node = _nodes[nodeIndex];

            if (node.FaceCount == 0)
            {
                Node left = _nodes[node.Children];
                Node right = _nodes[node.Children + 1];

                IntersectRayAABB(start, dir, left.Extents, out double distLeft);
                IntersectRayAABB(start, dir, right.Extents, out double distRight);

                int closest = node.Children;
                int furthest = node.Children + 1;
                double distClosest = distLeft, distFurthest = distRight;
                if (distRight < distLeft)
                {
                    closest = node.Children + 1;
                    furthest = node.Children;
                    (distClosest, distFurthest) = (distFurthest, distClosest);
                }

                if (distClosest < outT)
                {
                    TraceRecursive(closest, start, dir, ref outT, ref outU, ref outV, ref outW, ref faceSign, ref faceIndex);
                }

                if (distFurthest < outT)
                {
                    TraceRecursive(furthest, start, dir, ref outT, ref outU, ref outV, ref outW, ref faceSign, ref faceIndex);
                }

                return;
            }

            for (int i = 0; i < node.FaceCount; i++)
            {
                int face = _faces[node.FaceOffset + i];
                Vec3d a = _vertices[_indices[face * 3]];
                Vec3d b = _vertices[_indices[face * 3 + 1]];
                Vec3d c = _vertices[_indices[face * 3 + 2]];

                if (IntersectRayTriTwoSided(start, dir, a, b, c, out double t, out double u, out double v, out double w, out double sign) && t < outT)
                {
                    outT = t;
                    outU = u;
                    outV = v;
                    outW = w;
                    faceSign = sign;
                    faceIndex = face;
                }
            }
        }

        private void GetClosestPointWithinDistanceSqRecursive(int nodeIndex, Vec3d point, ref double outDistSq, ref double outV, ref double outW, ref int outFaceIndex, ref Vec3d closestPoint)
        {
            Node node = _nodes[nodeIndex];

            if (node.FaceCount == 0)
            {
                Node left = _nodes[node.Children];
                Node right = _nodes[node.Children + 1];

                Vec3d leftPoint = left.Extents.ClosestPoint(point);
                Vec3d rightPoint = right.Extents.ClosestPoint(point);

                int closest = node.Children;
                int furthest = node.Children + 1;
                double distClosest = (point - leftPoint).LengthSquared;
                double distFurthest = (point - rightPoint).LengthSquared;
                if (distFurthest < distClosest)
                {
                    closest = node.Children + 1;
                    furthest = node.Children;
                    (distClosest, distFurthest) = (distFurthest, distClosest);
                }

                if (distClosest < outDistSq)
                {
                    GetClosestPointWithinDistanceSqRecursive(closest, point, ref outDistSq, ref outV, ref outW, ref outFaceIndex, ref closestPoint);
                }

                if (distFurthest < outDistSq)
                {
                    GetClosestPointWithinDistanceSqRecursive(furthest, point, ref outDistSq, ref outV, ref outW, ref outFaceIndex, ref closestPoint);
                }

                return;
            }

            for (int i = 0; i < node.FaceCount; i++)
            {
                int face = _faces[node.FaceOffset + i];
                Vec3d a = _vertices[_indices[face * 3]];
                Vec3d b = _vertices[_indices[face * 3 + 1]];
                Vec3d c = _vertices[_indices[face * 3 + 2]];

                Vec3d closest = ClosestPointOnTriangle(a, b, c, point, out double v, out double w);
                double distSq = (closest - point).LengthSquared;
                if (distSq < outDistSq)
                {
                    closestPoint = closest;
                    outDistSq = distSq;
                    outV = v;
                    outW = w;
                    outFaceIndex = face;
                }
            }
        }

        // RTCD 5.1.5 (slab test). On a failing path, t is set to a sentinel the caller already treats
        // as "no hit" (see the file header); upstream instead leaves its output parameter untouched.
        private static bool IntersectRayAABB(Vec3d start, Vec3d dir, Bounds3d bounds, out double t)
        {
            bool inside = true;
            double ta0 = -1, ta1 = -1, ta2 = -1;

            for (int i = 0; i < 3; i++)
            {
                double s = start[i], d = dir[i], lo = bounds.Min[i], hi = bounds.Max[i];
                double candidate = -1;
                if (s < lo)
                {
                    if (d != 0.0) candidate = (lo - s) / d;
                    inside = false;
                }
                else if (s > hi)
                {
                    if (d != 0.0) candidate = (hi - s) / d;
                    inside = false;
                }

                switch (i)
                {
                    case 0: ta0 = candidate; break;
                    case 1: ta1 = candidate; break;
                    default: ta2 = candidate; break;
                }
            }

            if (inside)
            {
                t = 0.0;
                return true;
            }

            double tmax = new Vec3d(ta0, ta1, ta2).MaxCoeff(out int taxis);
            if (tmax < 0.0)
            {
                t = double.PositiveInfinity;
                return false;
            }

            Vec3d hit = start + dir * tmax;
            if ((hit.X < bounds.Min.X || hit.X > bounds.Max.X) && taxis != 0) { t = double.PositiveInfinity; return false; }
            if ((hit.Y < bounds.Min.Y || hit.Y > bounds.Max.Y) && taxis != 1) { t = double.PositiveInfinity; return false; }
            if ((hit.Z < bounds.Min.Z || hit.Z > bounds.Max.Z) && taxis != 2) { t = double.PositiveInfinity; return false; }

            t = tmax;
            return true;
        }

        // Moller-Trumbore, two-sided. `n`, `d`, `t`, `u`, `v`, `w` and hit/no-hit below are upstream's
        // formula exactly (ab.Cross(ac), not swapped: swapping it would also flip `ood = 1/d`, which
        // v, w and t are all computed from, corrupting the hit location along with the sign - this was
        // checked by running it that way first, not assumed). Only the final `sign` assignment departs
        // from upstream; see its own comment below.
        private static bool IntersectRayTriTwoSided(Vec3d p, Vec3d dir, Vec3d a, Vec3d b, Vec3d c, out double t, out double u, out double v, out double w, out double sign)
        {
            Vec3d ab = b - a;
            Vec3d ac = c - a;
            Vec3d n = Vec3d.Cross(ab, ac);

            double d = -Vec3d.Dot(dir, n);
            double ood = 1.0 / d; // infinity arithmetic handles d == 0, as upstream relies on.
            Vec3d ap = p - a;

            t = Vec3d.Dot(ap, n) * ood;
            if (t < 0.0)
            {
                u = v = w = sign = 0.0;
                return false;
            }

            Vec3d e = Vec3d.Cross(ap, dir); // == -dir.Cross(ap)
            v = Vec3d.Dot(ac, e) * ood;
            if (v < 0.0 || v > 1.0)
            {
                u = w = sign = 0.0;
                return false;
            }

            w = -Vec3d.Dot(ab, e) * ood;
            if (w < 0.0 || v + w > 1.0)
            {
                u = sign = 0.0;
                return false;
            }

            u = 1.0 - v - w;

            // Upstream returns sign = d here. TriangleMesh's one documented winding convention is
            // counter-clockwise-from-outside; for that convention, `d` is positive when the ray opposes
            // the hit face's true outward normal (an "entering" hit) and negative when it aligns with
            // it (an "exiting" hit) - the opposite of what Volume.RaycastFill's counting TraceRay
            // overload assumes when it treats faceSign >= 0 as "insideCount" evidence (ported with that
            // comparison unchanged). Negating here instead of touching that comparison keeps every
            // literal branch in this file matching upstream's own source; verified with a ray fired
            // from a closed box's dead center outward, which must read as "inside".
            sign = -d;
            return true;
        }

        // RTCD 5.1.5, page 142.
        private static Vec3d ClosestPointOnTriangle(Vec3d a, Vec3d b, Vec3d c, Vec3d p, out double v, out double w)
        {
            Vec3d ab = b - a;
            Vec3d ac = c - a;
            Vec3d ap = p - a;

            double d1 = Vec3d.Dot(ab, ap);
            double d2 = Vec3d.Dot(ac, ap);
            if (d1 <= 0.0 && d2 <= 0.0)
            {
                v = 0.0;
                w = 0.0;
                return a;
            }

            Vec3d bp = p - b;
            double d3 = Vec3d.Dot(ab, bp);
            double d4 = Vec3d.Dot(ac, bp);
            if (d3 >= 0.0 && d4 <= d3)
            {
                v = 1.0;
                w = 0.0;
                return b;
            }

            double vc = d1 * d4 - d3 * d2;
            if (vc <= 0.0 && d1 >= 0.0 && d3 <= 0.0)
            {
                v = d1 / (d1 - d3);
                w = 0.0;
                return a + ab * v;
            }

            Vec3d cp = p - c;
            double d5 = Vec3d.Dot(ab, cp);
            double d6 = Vec3d.Dot(ac, cp);
            if (d6 >= 0.0 && d5 <= d6)
            {
                v = 0.0;
                w = 1.0;
                return c;
            }

            double vb = d5 * d2 - d1 * d6;
            if (vb <= 0.0 && d2 >= 0.0 && d6 <= 0.0)
            {
                v = 0.0;
                w = d2 / (d2 - d6);
                return a + ac * w;
            }

            double va = d3 * d6 - d5 * d4;
            if (va <= 0.0 && (d4 - d3) >= 0.0 && (d5 - d6) >= 0.0)
            {
                w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                v = 1.0 - w;
                return b + (c - b) * w;
            }

            double denom = 1.0 / (va + vb + vc);
            v = vb * denom;
            w = vc * denom;
            return a + ab * v + ac * w;
        }

        private sealed class FaceCentroidComparer : IComparer<int>
        {
            private readonly Vec3d[] _vertices;
            private readonly int[] _indices;
            private readonly int _axis;

            public FaceCentroidComparer(Vec3d[] vertices, int[] indices, int axis)
            {
                _vertices = vertices;
                _indices = indices;
                _axis = axis;
            }

            public int Compare(int x, int y)
            {
                double cx = Centroid(x);
                double cy = Centroid(y);
                if (cx == cy)
                {
                    return x.CompareTo(y);
                }

                return cx < cy ? -1 : 1;
            }

            private double Centroid(int face)
            {
                Vec3d a = _vertices[_indices[face * 3]];
                Vec3d b = _vertices[_indices[face * 3 + 1]];
                Vec3d c = _vertices[_indices[face * 3 + 2]];
                return (a[_axis] + b[_axis] + c[_axis]) / 3.0;
            }
        }
    }
}
