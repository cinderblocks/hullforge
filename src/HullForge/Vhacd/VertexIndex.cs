using System.Collections.Generic;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). KdTree, KdTreeNode and VertexIndex (lines 3491-3936):
    // welds nearly-coincident vertices to the same index when a voxel-patch mesh is built (M5).
    //
    // Deviations from the upstream layout, none of which change which vertex a given query welds to:
    //  - `KdTreeNode::Search`'s general top-K path is not ported. `VertexIndex::GetIndex` is the only
    //    caller of it anywhere in VHACD.h, and it only ever calls `GetNearest`, which always passes
    //    `maxObjects == 1`. Upstream's own `count` bookkeeping (`count++`, then clamped back to
    //    `maxObjects`) means that with `maxObjects == 1` the `default:` (count >= 2) branch is
    //    mathematically unreachable and the `case 1:` branch only ever takes its "replace if closer"
    //    arm - the single-nearest-so-far tracking this port does directly. Same precedent as Googol's
    //    header comment: port only the operations actually called.
    //  - `KdTreeNode` is a plain class, not upstream's `NodeBundle`-pooled arena - same precedent as
    //    `JerezConvexHull`'s AABB-tree nodes: a .NET reference is already pointer-stable.
    //  - `SnapToGrid`'s `fmod` becomes C#'s `%` on `double`, which computes the identical IEEE-754
    //    truncated remainder. That operation is outside DESIGN.md section 5's literal list (`+ - * /`,
    //    `Math.Sqrt`, comparisons), so it is called out here rather than left silent; it is exact, so
    //    it does not introduce any cross-platform divergence.
    //  - `SaveAsObj` (a debug dump to a .obj file) is not ported: nothing in HullForge writes files
    //    from inside the decomposition algorithm itself.

    /// <summary>Welds points to a shared index: a new point within one <c>granularity</c> of an existing one reuses that one's index.</summary>
    internal sealed class VertexIndex
    {
        private readonly double _granularity;
        private readonly bool _snapToGrid;
        private readonly KdTree _tree = new();

        public VertexIndex(double granularity, bool snapToGrid)
        {
            _granularity = granularity;
            _snapToGrid = snapToGrid;
        }

        public int VertexCount => _tree.Count;

        public IReadOnlyList<Vec3d> Vertices => _tree.Vertices;

        public Vec3d SnapToGrid(Vec3d p) => new(Snap(p.X), Snap(p.Y), Snap(p.Z));

        private double Snap(double v) => v - v % _granularity;

        /// <summary>The index of the vertex at (or within one granularity of) <paramref name="p"/>; adds it first if none exists. <paramref name="isNew"/> says which happened.</summary>
        public int GetIndex(Vec3d p, out bool isNew)
        {
            if (_snapToGrid)
            {
                p = SnapToGrid(p);
            }

            int nearest = _tree.GetNearest(p, _granularity, out bool found);
            if (found)
            {
                isNew = false;
                return nearest;
            }

            isNew = true;
            return _tree.Add(p);
        }
    }

    internal sealed class KdTree
    {
        private sealed class Node
        {
            public readonly int Index;
            public Node? Left;
            public Node? Right;

            public Node(int index) => Index = index;
        }

        private readonly List<Vec3d> _vertices = new();
        private Node? _root;

        public int Count => _vertices.Count;

        public IReadOnlyList<Vec3d> Vertices => _vertices;

        public int Add(Vec3d v)
        {
            int index = _vertices.Count;
            _vertices.Add(v);
            var node = new Node(index);
            if (_root is null)
            {
                _root = node;
            }
            else
            {
                AddNode(_root, node, axis: 0);
            }

            return index;
        }

        /// <summary>The index of the nearest vertex within <paramref name="radius"/> of <paramref name="pos"/>, if any.</summary>
        public int GetNearest(Vec3d pos, double radius, out bool found)
        {
            found = false;
            if (_root is null)
            {
                return 0;
            }

            Node? nearest = null;
            double nearestDistSq = double.PositiveInfinity;
            SearchNearest(_root, axis: 0, pos, radius, ref nearest, ref nearestDistSq);
            if (nearest is null)
            {
                return 0;
            }

            found = true;
            return nearest.Index;
        }

        private void AddNode(Node current, Node toAdd, int axis)
        {
            Vec3d currentPos = _vertices[current.Index];
            Vec3d newPos = _vertices[toAdd.Index];
            int nextAxis = (axis + 1) % 3;

            if (newPos[axis] <= currentPos[axis])
            {
                if (current.Left is null)
                {
                    current.Left = toAdd;
                }
                else
                {
                    AddNode(current.Left, toAdd, nextAxis);
                }
            }
            else
            {
                if (current.Right is null)
                {
                    current.Right = toAdd;
                }
                else
                {
                    AddNode(current.Right, toAdd, nextAxis);
                }
            }
        }

        private void SearchNearest(Node node, int axis, Vec3d pos, double radius, ref Node? nearest, ref double nearestDistSq)
        {
            Vec3d position = _vertices[node.Index];
            Vec3d d = pos - position;
            int nextAxis = (axis + 1) % 3;

            Node? search1, search2 = null;
            if (d[axis] <= 0.0)
            {
                search1 = node.Left;
                if (-d[axis] < radius) search2 = node.Right;
            }
            else
            {
                search1 = node.Right;
                if (d[axis] < radius) search2 = node.Left;
            }

            double distSq = d.LengthSquared;
            if (distSq < radius * radius && distSq < nearestDistSq)
            {
                nearest = node;
                nearestDistSq = distSq;
            }

            if (search1 is not null) SearchNearest(search1, nextAxis, pos, radius, ref nearest, ref nearestDistSq);
            if (search2 is not null) SearchNearest(search2, nextAxis, pos, radius, ref nearest, ref nearestDistSq);
        }
    }
}
