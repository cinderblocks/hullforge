using System;
using System.Collections.Generic;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). The convex hull construction is credited upstream
    // to Julio Jerez <jerezjulio0@gmail.com> ("End of ConvexHull generation code by Julio Jerez"),
    // distributed under the same license.
    //
    // Deviations from the upstream layout, none of which change what hull a given input produces:
    //  - Upstream pools AABB-tree nodes and hull faces in fixed-capacity arenas purely so C++ pointers
    //    into them stay valid; a .NET reference is already stable, so nodes and faces here are
    //    ordinary heap objects and there is no pool to port.
    //  - Upstream's generic `Sort<T, Compare>` template (used only to dedupe coincident input points
    //    before building the AABB tree) is replaced by `Array.Sort` with an equivalent lexicographic
    //    comparer; the final deduped point set is the same either way; the generic sort is not itself
    //    part of the hull algorithm.
    //  - `BuildHull` threads the AABB tree root that `InitVertexArray`'s support-vertex queries may
    //    have pruned down into `CalculateConvexHull3D`. Upstream instead re-fetches its node pool's
    //    first-ever-allocated node there, which is the same node except when the whole input is small
    //    enough that the tree is a single leaf exhausted during the initial tetrahedron search.
    //  - `BuildTreeNew`, an alternate tree builder upstream never calls (`#if 1` always selects
    //    `BuildTreeOld`), is not ported.

    /// <summary>A vertex from the input cloud, with the "already placed on the hull" flag the support-vertex search and AABB-tree pruning need.</summary>
    internal struct ConvexHullVertex
    {
        public Vec3d Position;
        public bool Mark;

        public double this[int axis] => Position[axis];
    }

    /// <summary>A leaf holds up to <see cref="ClusterSize"/> point indices; everything else is a split node. A .NET reference gives pointer-stable nodes for free, so there is no backing pool to manage.</summary>
    internal sealed class ConvexHullAabbTreeNode
    {
        public const int ClusterSize = 8;

        public Vec3d Box0;
        public Vec3d Box1;
        public ConvexHullAabbTreeNode? Left;
        public ConvexHullAabbTreeNode? Right;
        public ConvexHullAabbTreeNode? Parent;
        public int Count;
        public readonly int[] Indices = new int[ClusterSize];
    }

    /// <summary>A plane as a unit normal plus the offset from the origin along it.</summary>
    internal readonly struct HullPlane
    {
        public readonly Vec3d Normal;
        public readonly double W;

        public HullPlane(Vec3d normal, double w)
        {
            Normal = normal;
            W = w;
        }

        public HullPlane(Vec3d p0, Vec3d p1, Vec3d p2)
        {
            Normal = Vec3d.Cross(p1 - p0, p2 - p0);
            W = -Vec3d.Dot(Normal, p0);
        }

        public HullPlane Scale(double s) => new(Normal * s, W * s);

        public double Evaluate(Vec3d point) => Vec3d.Dot(Normal, point) + W;
    }

    /// <summary>A single hull triangle. <see cref="Twin"/>[k] is the neighbor across the edge opposite <see cref="Index"/>[k].</summary>
    internal sealed class ConvexHullFace
    {
        public readonly int[] Index = new int[3];
        public readonly ConvexHullFace[] Twin = new ConvexHullFace[3];
        public bool Mark;
        public LinkedListNode<ConvexHullFace>? Node;

        // Membership in CalculateConvexHull3D's local boundaryFaces list. A separate node from Node
        // above (which tracks membership in the master face list) so either list can remove this face
        // in O(1); without it, removing "the face we are already holding" from boundaryFaces would
        // mean a value-equality linear scan of the whole list instead of an O(1) unlink by node.
        public LinkedListNode<ConvexHullFace>? BoundaryNode;

        /// <summary>
        /// Signed orientation of <paramref name="point"/> against this face's plane: negative means
        /// behind (inside), matching V-HACD's tetrahedron-volume sign convention, not necessarily
        /// HullForge's own outward-CCW convention (<see cref="HullForge.ConvexHull.Compute"/> corrects
        /// for that once at the end, the same way <c>MeshBuilder.Build</c> does for test fixtures).
        /// A fast double-precision determinant is used first; only when its own error bound can't rule
        /// out the sign does this fall back to an exact <see cref="Googol"/> determinant.
        /// </summary>
        public double Evaluate(Vec3d[] pointArray, Vec3d point)
        {
            Vec3d p0 = pointArray[Index[0]];
            Vec3d p1 = pointArray[Index[1]];
            Vec3d p2 = pointArray[Index[2]];

            double det = Determinant3x3(p2 - p0, p1 - p0, point - p0, out double error);

            // The precision is the machine epsilon of a float, not a double: V-HACD's comment notes
            // this is deliberate, trading a few false fallbacks to the exact path for many fewer exact
            // paths overall, since a double-precision threshold would discard correct fast results.
            double precision = 1.0 / (1 << 24);
            double errorBound = error * precision;
            if (Math.Abs(det) > errorBound)
            {
                return det;
            }

            var p0g = new GoogolVec3(p0);
            var p1g = new GoogolVec3(p1);
            var p2g = new GoogolVec3(p2);
            var pointg = new GoogolVec3(point);
            return (double)DeterminantExact(p2g - p0g, p1g - p0g, pointg - p0g);
        }

        public HullPlane GetPlaneEquation(Vec3d[] pointArray, out bool isValid)
        {
            Vec3d p0 = pointArray[Index[0]];
            Vec3d p1 = pointArray[Index[1]];
            Vec3d p2 = pointArray[Index[2]];
            var plane = new HullPlane(p0, p1, p2);

            isValid = false;
            double mag2 = Vec3d.Dot(plane.Normal, plane.Normal);
            if (mag2 > 1.0e-16)
            {
                isValid = true;
                plane = plane.Scale(1.0 / Math.Sqrt(mag2));
            }

            return plane;
        }

        private static double Determinant3x3(Vec3d row0, Vec3d row1, Vec3d row2, out double error)
        {
            double det = 0.0;
            error = 0.0;

            double a01Xa12 = row0.Y * row1.Z;
            double a02Xa11 = row0.Z * row1.Y;
            error += (Math.Abs(a01Xa12) + Math.Abs(a02Xa11)) * Math.Abs(row2.X);
            det += (a01Xa12 - a02Xa11) * row2.X;

            double a00Xa12 = row0.X * row1.Z;
            double a02Xa10 = row0.Z * row1.X;
            error += (Math.Abs(a00Xa12) + Math.Abs(a02Xa10)) * Math.Abs(row2.Y);
            det -= (a00Xa12 - a02Xa10) * row2.Y;

            double a00Xa11 = row0.X * row1.Y;
            double a01Xa10 = row0.Y * row1.X;
            error += (Math.Abs(a00Xa11) + Math.Abs(a01Xa10)) * Math.Abs(row2.Z);
            det += (a00Xa11 - a01Xa10) * row2.Z;

            return det;
        }

        private static Googol DeterminantExact(GoogolVec3 row0, GoogolVec3 row1, GoogolVec3 row2)
        {
            Googol det = new(0.0);

            Googol a01Xa12 = row0.Y * row1.Z;
            Googol a02Xa11 = row0.Z * row1.Y;
            det += (a01Xa12 - a02Xa11) * row2.X;

            Googol a00Xa12 = row0.X * row1.Z;
            Googol a02Xa10 = row0.Z * row1.X;
            det -= (a00Xa12 - a02Xa10) * row2.Y;

            Googol a00Xa11 = row0.X * row1.Y;
            Googol a01Xa10 = row0.Y * row1.X;
            det += (a00Xa11 - a01Xa10) * row2.Z;

            return det;
        }
    }

    /// <summary>The three coordinates of a point as exact <see cref="Googol"/> values, for the orientation predicate's fallback path only.</summary>
    internal readonly struct GoogolVec3
    {
        public readonly Googol X, Y, Z;

        public GoogolVec3(Googol x, Googol y, Googol z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public GoogolVec3(Vec3d v) : this(new Googol(v.X), new Googol(v.Y), new Googol(v.Z))
        {
        }

        public static GoogolVec3 operator -(GoogolVec3 a, GoogolVec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    }

    /// <summary>
    /// Incremental 3D convex hull with a vertex cap and a distance tolerance, by Julio Jerez. See the
    /// file header for where this port's bookkeeping (not its arithmetic) departs from upstream.
    /// </summary>
    internal sealed class JerezConvexHull
    {
        private Vec3d[] _vertexPool = Array.Empty<Vec3d>();
        private double _diag;
        private readonly LinkedList<ConvexHullFace> _faces = new();
        private readonly ConvexHullAabbTreeNode?[] _supportStack = new ConvexHullAabbTreeNode?[64];
        private readonly double[] _supportProjection = new double[64];

        /// <summary>Every vertex actually used by <see cref="Faces"/>; empty when the input had fewer than 4 points or was degenerate (collinear, coplanar, or fully coincident).</summary>
        public IReadOnlyList<Vec3d> VertexPool => _vertexPool;

        /// <summary>The hull's triangles, in construction order. Winding follows V-HACD's own sign convention, not necessarily outward-CCW; see <see cref="ConvexHullFace.Evaluate"/>.</summary>
        public LinkedList<ConvexHullFace> Faces => _faces;

        public static JerezConvexHull Build(Vec3d[] vertexCloud, double distTol, int maxVertexCount = int.MaxValue)
        {
            var hull = new JerezConvexHull();
            if (vertexCloud.Length >= 4)
            {
                hull.BuildHull(vertexCloud, distTol, maxVertexCount);
            }

            return hull;
        }

        private void BuildHull(Vec3d[] vertexCloud, double distTol, int maxVertexCount)
        {
            var points = new ConvexHullVertex[vertexCloud.Length];
            for (int i = 0; i < vertexCloud.Length; i++)
            {
                points[i].Position = vertexCloud[i];
            }

            int count = InitVertexArray(ref points, out ConvexHullAabbTreeNode? tree);

            if (_vertexPool.Length >= 4)
            {
                CalculateConvexHull3D(ref tree, points, count, distTol, maxVertexCount);
            }
        }

        private int InitVertexArray(ref ConvexHullVertex[] points, out ConvexHullAabbTreeNode? tree)
        {
            tree = BuildTreeOld(ref points);
            int count = points.Length;
            if (count < 4 || tree is null)
            {
                _vertexPool = Array.Empty<Vec3d>();
                return count;
            }

            _vertexPool = new Vec3d[count];
            Vec3d boxSize = tree.Box1 - tree.Box0;
            _diag = boxSize.Length;

            Vec3d[] normalMap = NormalMap.Normal;

            int index0 = SupportVertex(ref tree, points, normalMap[0]);
            _vertexPool[0] = points[index0].Position;
            points[index0].Mark = true;

            bool validTetrahedrum = false;
            Vec3d e1 = default;
            int i;
            for (i = 1; i < normalMap.Length; i++)
            {
                int index = SupportVertex(ref tree, points, normalMap[i]);
                e1 = points[index].Position - _vertexPool[0];
                if (e1.LengthSquared > 1.0e-4 * _diag * _diag)
                {
                    _vertexPool[1] = points[index].Position;
                    points[index].Mark = true;
                    validTetrahedrum = true;
                    break;
                }
            }

            if (!validTetrahedrum)
            {
                _vertexPool = Array.Empty<Vec3d>();
                return count;
            }

            validTetrahedrum = false;
            Vec3d normal = default;
            for (i = 2; i < normalMap.Length; i++)
            {
                int index = SupportVertex(ref tree, points, normalMap[i]);
                Vec3d e2 = points[index].Position - _vertexPool[0];
                normal = Vec3d.Cross(e1, e2);
                if (normal.Length > 1.0e-4 * _diag * _diag)
                {
                    _vertexPool[2] = points[index].Position;
                    points[index].Mark = true;
                    validTetrahedrum = true;
                    break;
                }
            }

            if (!validTetrahedrum)
            {
                _vertexPool = Array.Empty<Vec3d>();
                return count;
            }

            validTetrahedrum = TryFindFourthVertex(ref tree, points, normalMap, normal, out int fourthIndex);
            if (!validTetrahedrum)
            {
                _vertexPool = Array.Empty<Vec3d>();
                return count;
            }

            _vertexPool[3] = points[fourthIndex].Position;
            points[fourthIndex].Mark = true;

            Array.Resize(ref _vertexPool, 4);
            double volume = TetrahedrumVolume(_vertexPool[0], _vertexPool[1], _vertexPool[2], _vertexPool[3]);
            if (volume > 0.0)
            {
                (_vertexPool[2], _vertexPool[3]) = (_vertexPool[3], _vertexPool[2]);
            }

            return count;
        }

        private bool TryFindFourthVertex(ref ConvexHullAabbTreeNode? tree, ConvexHullVertex[] points, Vec3d[] normalMap, Vec3d normal, out int fourthIndex)
        {
            int index = SupportVertex(ref tree, points, normal);
            Vec3d e3 = points[index].Position - _vertexPool[0];
            double err = Vec3d.Dot(normal, e3);
            if (Math.Abs(err) > 1.0e-6 * _diag * _diag)
            {
                fourthIndex = index;
                return true;
            }

            Vec3d negatedNormal = normal * -1.0;
            index = SupportVertex(ref tree, points, negatedNormal);
            e3 = points[index].Position - _vertexPool[0];
            if (Math.Abs(Vec3d.Dot(normal, e3)) > 1.0e-6 * _diag * _diag)
            {
                fourthIndex = index;
                return true;
            }

            for (int i = 3; i < normalMap.Length; i++)
            {
                index = SupportVertex(ref tree, points, normalMap[i]);
                e3 = points[index].Position - _vertexPool[0];
                if (Math.Abs(Vec3d.Dot(normal, e3)) > 1.0e-6 * _diag * _diag)
                {
                    fourthIndex = index;
                    return true;
                }
            }

            fourthIndex = -1;
            return false;
        }

        private static double TetrahedrumVolume(Vec3d p0, Vec3d p1, Vec3d p2, Vec3d p3) =>
            Vec3d.Dot(p3 - p0, Vec3d.Cross(p1 - p0, p2 - p0));

        private static ConvexHullAabbTreeNode? BuildTreeOld(ref ConvexHullVertex[] points)
        {
            points = GetUniquePoints(points);
            int count = points.Length;
            return count < 4 ? null : BuildTreeRecurse(null, points.AsSpan(), 0);
        }

        private static ConvexHullVertex[] GetUniquePoints(ConvexHullVertex[] points)
        {
            var sorted = (ConvexHullVertex[])points.Clone();
            Array.Sort(sorted, (a, b) => CompareLexicographic(a.Position, b.Position));

            if (sorted.Length == 0)
            {
                return sorted;
            }

            int indexCount = 0;
            for (int i = 1; i < sorted.Length; i++)
            {
                if (CompareLexicographic(sorted[indexCount].Position, sorted[i].Position) != 0)
                {
                    indexCount++;
                    sorted[indexCount] = sorted[i];
                }
            }

            Array.Resize(ref sorted, indexCount + 1);
            return sorted;
        }

        private static int CompareLexicographic(Vec3d a, Vec3d b)
        {
            if (a.X != b.X) return a.X < b.X ? -1 : 1;
            if (a.Y != b.Y) return a.Y < b.Y ? -1 : 1;
            if (a.Z != b.Z) return a.Z < b.Z ? -1 : 1;
            return 0;
        }

        private static ConvexHullAabbTreeNode BuildTreeRecurse(ConvexHullAabbTreeNode? parent, Span<ConvexHullVertex> points, int baseIndex)
        {
            int count = points.Length;
            Vec3d minP = new(1.0e15);
            Vec3d maxP = new(-1.0e15);
            ConvexHullAabbTreeNode tree;

            if (count <= ConvexHullAabbTreeNode.ClusterSize)
            {
                var clump = new ConvexHullAabbTreeNode { Count = count };
                for (int i = 0; i < count; i++)
                {
                    clump.Indices[i] = i + baseIndex;
                    Vec3d p = points[i].Position;
                    minP = Vec3d.CWiseMin(minP, p);
                    maxP = Vec3d.CWiseMax(maxP, p);
                }

                tree = clump;
            }
            else
            {
                Vec3d median = new(0.0);
                Vec3d varian = new(0.0);
                for (int i = 0; i < count; i++)
                {
                    Vec3d p = points[i].Position;
                    minP = Vec3d.CWiseMin(minP, p);
                    maxP = Vec3d.CWiseMax(maxP, p);
                    median += p;
                    varian += Vec3d.CWiseMul(p, p);
                }

                varian = varian * count - Vec3d.CWiseMul(median, median);
                int axis = 0;
                double maxVarian = -1.0e10;
                for (int i = 0; i < 3; i++)
                {
                    if (varian[i] > maxVarian)
                    {
                        axis = i;
                        maxVarian = varian[i];
                    }
                }

                Vec3d center = median * (1.0 / count);
                double test = center[axis];

                int i0 = 0;
                int i1 = count - 1;
                do
                {
                    for (; i0 <= i1; i0++)
                    {
                        if (points[i0].Position[axis] > test)
                        {
                            break;
                        }
                    }

                    for (; i1 >= i0; i1--)
                    {
                        if (points[i1].Position[axis] < test)
                        {
                            break;
                        }
                    }

                    if (i0 < i1)
                    {
                        (points[i0], points[i1]) = (points[i1], points[i0]);
                        i0++;
                        i1--;
                    }
                } while (i0 <= i1);

                if (i0 == 0) i0 = count / 2;
                if (i0 >= count - 1) i0 = count / 2;

                var node = new ConvexHullAabbTreeNode();
                node.Left = BuildTreeRecurse(node, points.Slice(0, i0), baseIndex);
                node.Right = BuildTreeRecurse(node, points.Slice(i0), i0 + baseIndex);
                tree = node;
            }

            tree.Parent = parent;

            // Upstream inflates by a *float* literal (1.0e-3f) promoted to double, not a true double
            // 1.0e-3; matched here on purpose since the comment there warns the compiler's rounding of
            // that literal changes decomposition results.
            Vec3d inflate = new((double)1.0e-3f);
            tree.Box0 = minP - inflate;
            tree.Box1 = maxP + inflate;
            return tree;
        }

        private int SupportVertex(ref ConvexHullAabbTreeNode? treeRoot, ConvexHullVertex[] points, Vec3d dir, bool removeEntry = true)
        {
            ConvexHullAabbTreeNode?[] stackPool = _supportStack;
            double[] aabbProjection = _supportProjection;

            int index = -1;
            int stack = 1;
            stackPool[0] = treeRoot;
            aabbProjection[0] = 1.0e20;
            double maxProj = -1.0e20;
            int ix = dir.X > 0.0 ? 1 : 0;
            int iy = dir.Y > 0.0 ? 1 : 0;
            int iz = dir.Z > 0.0 ? 1 : 0;

            while (stack != 0)
            {
                stack--;
                double boxSupportValue = aabbProjection[stack];
                if (boxSupportValue <= maxProj)
                {
                    continue;
                }

                ConvexHullAabbTreeNode me = stackPool[stack]!;

                if (me.Left != null && me.Right != null)
                {
                    Vec3d leftSupportPoint = SupportCorner(me.Left, ix, iy, iz);
                    double leftSupportDist = Vec3d.Dot(leftSupportPoint, dir);

                    Vec3d rightSupportPoint = SupportCorner(me.Right, ix, iy, iz);
                    double rightSupportDist = Vec3d.Dot(rightSupportPoint, dir);

                    if (rightSupportDist >= leftSupportDist)
                    {
                        aabbProjection[stack] = leftSupportDist;
                        stackPool[stack] = me.Left;
                        stack++;
                        aabbProjection[stack] = rightSupportDist;
                        stackPool[stack] = me.Right;
                        stack++;
                    }
                    else
                    {
                        aabbProjection[stack] = rightSupportDist;
                        stackPool[stack] = me.Right;
                        stack++;
                        aabbProjection[stack] = leftSupportDist;
                        stackPool[stack] = me.Left;
                        stack++;
                    }
                }
                else
                {
                    ConvexHullAabbTreeNode cluster = me;
                    for (int i = 0; i < cluster.Count; i++)
                    {
                        int pointIndex = cluster.Indices[i];
                        if (!points[pointIndex].Mark)
                        {
                            double dist = Vec3d.Dot(points[pointIndex].Position, dir);
                            if (dist > maxProj)
                            {
                                maxProj = dist;
                                index = pointIndex;
                            }
                        }
                        else if (removeEntry)
                        {
                            cluster.Indices[i] = cluster.Indices[cluster.Count - 1];
                            cluster.Count--;
                            i--;
                        }
                    }

                    if (cluster.Count == 0)
                    {
                        ConvexHullAabbTreeNode? parent = cluster.Parent;
                        if (parent != null)
                        {
                            ConvexHullAabbTreeNode sibling = parent.Left != cluster ? parent.Left! : parent.Right!;
                            ConvexHullAabbTreeNode? grandParent = parent.Parent;
                            if (grandParent != null)
                            {
                                sibling.Parent = grandParent;
                                if (grandParent.Right == parent)
                                {
                                    grandParent.Right = sibling;
                                }
                                else
                                {
                                    grandParent.Left = sibling;
                                }
                            }
                            else
                            {
                                sibling.Parent = null;
                                treeRoot = sibling;
                            }
                        }
                    }
                }
            }

            return index;
        }

        private static Vec3d SupportCorner(ConvexHullAabbTreeNode node, int ix, int iy, int iz) => new(
            ix == 1 ? node.Box1.X : node.Box0.X,
            iy == 1 ? node.Box1.Y : node.Box0.Y,
            iz == 1 ? node.Box1.Z : node.Box0.Z);

        private ConvexHullFace AddFace(int i0, int i1, int i2)
        {
            var face = new ConvexHullFace();
            face.Index[0] = i0;
            face.Index[1] = i1;
            face.Index[2] = i2;
            face.Node = _faces.AddLast(face);
            return face;
        }

        private void CalculateConvexHull3D(ref ConvexHullAabbTreeNode? vertexTree, ConvexHullVertex[] points, int count, double distTol, int maxVertexCount)
        {
            distTol = Math.Abs(distTol) * _diag;

            ConvexHullFace f0 = AddFace(0, 1, 2);
            ConvexHullFace f1 = AddFace(0, 2, 3);
            ConvexHullFace f2 = AddFace(2, 1, 3);
            ConvexHullFace f3 = AddFace(1, 0, 3);

            f0.Twin[0] = f3; f0.Twin[1] = f2; f0.Twin[2] = f1;
            f1.Twin[0] = f0; f1.Twin[1] = f2; f1.Twin[2] = f3;
            f2.Twin[0] = f0; f2.Twin[1] = f3; f2.Twin[2] = f1;
            f3.Twin[0] = f0; f3.Twin[1] = f1; f3.Twin[2] = f2;

            var boundaryFaces = new LinkedList<ConvexHullFace>();
            f0.BoundaryNode = boundaryFaces.AddLast(f0);
            f1.BoundaryNode = boundaryFaces.AddLast(f1);
            f2.BoundaryNode = boundaryFaces.AddLast(f2);
            f3.BoundaryNode = boundaryFaces.AddLast(f3);

            Array.Resize(ref _vertexPool, count);

            count -= 4;
            maxVertexCount -= 4;
            int currentIndex = 4;

            var stack = new List<ConvexHullFace>();
            var coneList = new List<ConvexHullFace>();
            var deleteList = new List<ConvexHullFace>();

            while (boundaryFaces.Count > 0 && count > 0 && maxVertexCount > 0)
            {
                ConvexHullFace face = boundaryFaces.Last!.Value;
                HullPlane planeEquation = face.GetPlaneEquation(_vertexPool, out bool isValid);

                int index = 0;
                double dist = 0.0;
                Vec3d p = default;
                if (isValid)
                {
                    index = SupportVertex(ref vertexTree, points, planeEquation.Normal);
                    p = points[index].Position;
                    dist = planeEquation.Evaluate(p);
                }

                if (isValid && dist >= distTol && face.Evaluate(_vertexPool, p) < 0.0)
                {
                    stack.Add(face);
                    deleteList.Clear();
                    while (stack.Count > 0)
                    {
                        ConvexHullFace face1 = stack[stack.Count - 1];
                        stack.RemoveAt(stack.Count - 1);

                        if (!face1.Mark && face1.Evaluate(_vertexPool, p) < 0.0)
                        {
                            deleteList.Add(face1);
                            face1.Mark = true;
                            foreach (ConvexHullFace twin in face1.Twin)
                            {
                                if (!twin.Mark)
                                {
                                    stack.Add(twin);
                                }
                            }
                        }
                    }

                    _vertexPool[currentIndex] = points[index].Position;
                    points[index].Mark = true;

                    coneList.Clear();
                    foreach (ConvexHullFace face1 in deleteList)
                    {
                        for (int j0 = 0; j0 < 3; j0++)
                        {
                            ConvexHullFace twin = face1.Twin[j0];
                            if (!twin.Mark)
                            {
                                int j1 = j0 == 2 ? 0 : j0 + 1;
                                ConvexHullFace newFace = AddFace(currentIndex, face1.Index[j0], face1.Index[j1]);
                                newFace.BoundaryNode = boundaryFaces.AddFirst(newFace);

                                newFace.Twin[1] = twin;
                                for (int k = 0; k < 3; k++)
                                {
                                    if (twin.Twin[k] == face1)
                                    {
                                        twin.Twin[k] = newFace;
                                    }
                                }

                                coneList.Add(newFace);
                            }
                        }
                    }

                    for (int i = 0; i < coneList.Count - 1; i++)
                    {
                        ConvexHullFace faceA = coneList[i];
                        for (int j = i + 1; j < coneList.Count; j++)
                        {
                            ConvexHullFace faceB = coneList[j];
                            if (faceA.Index[2] == faceB.Index[1])
                            {
                                faceA.Twin[2] = faceB;
                                faceB.Twin[0] = faceA;
                                break;
                            }
                        }

                        for (int j = i + 1; j < coneList.Count; j++)
                        {
                            ConvexHullFace faceB = coneList[j];
                            if (faceA.Index[1] == faceB.Index[2])
                            {
                                faceA.Twin[0] = faceB;
                                faceB.Twin[2] = faceA;
                                break;
                            }
                        }
                    }

                    foreach (ConvexHullFace face1 in deleteList)
                    {
                        // A face reaching deleteList may have already left boundaryFaces earlier (it
                        // settled when some prior point's plane test passed), so only unlink it if it
                        // is still a member - Remove(node) throws for a node no longer owned by this list.
                        if (face1.BoundaryNode != null)
                        {
                            boundaryFaces.Remove(face1.BoundaryNode);
                            face1.BoundaryNode = null;
                        }

                        _faces.Remove(face1.Node!);
                    }

                    maxVertexCount--;
                    currentIndex++;
                    count--;
                }
                else
                {
                    boundaryFaces.Remove(face.BoundaryNode!);
                    face.BoundaryNode = null;
                }
            }

            Array.Resize(ref _vertexPool, currentIndex);
        }
    }
}
