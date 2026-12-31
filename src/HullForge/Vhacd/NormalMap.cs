using System;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). Corresponds to the convex hull builder's
    // ndNormalMap, credited upstream to Julio Jerez <jerezjulio0@gmail.com> ("End of ConvexHull
    // generation code by Julio Jerez").
    //
    // 128 directions spread roughly evenly over the unit sphere: an octahedron's 8 faces, each
    // tessellated 2 levels deep (4^2 = 16 sub-triangles per face). JerezConvexHull.InitVertexArray
    // walks these in order to find an initial tetrahedron; the walk order affects which point a tied
    // support query picks, so the tessellation and the bit-reversed slot assignment are kept exactly
    // as upstream rather than just "128 unit vectors in some order".
    internal static class NormalMap
    {
        public static readonly Vec3d[] Normal = Build();

        private static Vec3d[] Build()
        {
            var normal = new Vec3d[128];
            var p0 = new Vec3d(1.0, 0.0, 0.0);
            var p1 = new Vec3d(-1.0, 0.0, 0.0);
            var p2 = new Vec3d(0.0, 1.0, 0.0);
            var p3 = new Vec3d(0.0, -1.0, 0.0);
            var p4 = new Vec3d(0.0, 0.0, 1.0);
            var p5 = new Vec3d(0.0, 0.0, -1.0);

            int count = 0;
            const int subdivisions = 2;
            TessellateTriangle(normal, subdivisions, p4, p0, p2, ref count);
            TessellateTriangle(normal, subdivisions, p0, p5, p2, ref count);
            TessellateTriangle(normal, subdivisions, p5, p1, p2, ref count);
            TessellateTriangle(normal, subdivisions, p1, p4, p2, ref count);
            TessellateTriangle(normal, subdivisions, p0, p4, p3, ref count);
            TessellateTriangle(normal, subdivisions, p5, p0, p3, ref count);
            TessellateTriangle(normal, subdivisions, p1, p5, p3, ref count);
            TessellateTriangle(normal, subdivisions, p4, p1, p3, ref count);
            return normal;
        }

        private static void TessellateTriangle(Vec3d[] normal, int level, Vec3d p0, Vec3d p1, Vec3d p2, ref int count)
        {
            if (level > 0)
            {
                Vec3d p01 = (p0 + p1) * (1.0 / (p0 + p1).Length);
                Vec3d p12 = (p1 + p2) * (1.0 / (p1 + p2).Length);
                Vec3d p20 = (p2 + p0) * (1.0 / (p2 + p0).Length);

                TessellateTriangle(normal, level - 1, p0, p01, p20, ref count);
                TessellateTriangle(normal, level - 1, p1, p12, p01, ref count);
                TessellateTriangle(normal, level - 1, p2, p20, p12, ref count);
                TessellateTriangle(normal, level - 1, p01, p12, p20, ref count);
            }
            else
            {
                Vec3d faceNormal = Vec3d.Cross(p1 - p0, p2 - p0);
                faceNormal *= 1.0 / faceNormal.Length;
                int index = BitReversal(count, normal.Length);
                normal[index] = faceNormal;
                count++;
            }
        }

        /// <summary>Reverses the low bits of <paramref name="v"/> within the bit width of <paramref name="baseCount"/> (a power of two).</summary>
        private static int BitReversal(int v, int baseCount)
        {
            int x = 0;
            int power = HighestSetBit(baseCount) - 1;
            do
            {
                x += (v & 1) << power;
                v >>= 1;
                power--;
            } while (v != 0);

            return x;
        }

        private static int HighestSetBit(int x)
        {
            int exp = -1;
            for (; x != 0; x >>= 1)
            {
                exp++;
            }

            return exp;
        }
    }
}
