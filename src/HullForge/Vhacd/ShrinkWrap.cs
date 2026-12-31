using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). ShrinkWrap (lines 5637-5669): projects a finished
    // hull's vertices onto the nearest point of the original source mesh within one voxel, then
    // rebuilds and caps the hull to the configured vertex count.
    //
    // This fork's ShrinkWrap is much shorter than the ~70-line, 10-step algorithm VHACD.h's own
    // comment block above it describes (per-vertex mean-normal extrusion, a raycast back toward the
    // source, backface/distance/containment rejection): none of that runs in the actual function body
    // here, which only calls AABBTree::GetClosestPointWithinDistance. Ported as this fork's code
    // actually is, not as its comment describes it to have once been.
    internal static class ShrinkWrap
    {
        /// <summary>
        /// Projects every vertex of <paramref name="source"/> onto the nearest point of
        /// <paramref name="sourceMeshTree"/> within <paramref name="distanceThreshold"/> when
        /// <paramref name="projectVertices"/> is set, then always rebuilds the hull capped to
        /// <paramref name="maxVertexCount"/> vertices. Falls back to <paramref name="source"/>
        /// unchanged if that rebuild fails (degenerate projected point set) - the projected positions
        /// are discarded in that case, not partially applied.
        /// </summary>
        public static ConvexHullCore.Result Apply(
            ConvexHullCore.Result source, AabbTree sourceMeshTree, int maxVertexCount, double distanceThreshold, bool projectVertices)
        {
            var projected = new Vec3d[source.Vertices.Length];
            for (int i = 0; i < projected.Length; i++)
            {
                Vec3d p = source.Vertices[i];
                if (projectVertices && sourceMeshTree.GetClosestPointWithinDistance(p, distanceThreshold, out Vec3d closest))
                {
                    p = closest;
                }

                projected[i] = p;
            }

            return ConvexHullCore.TryCompute(projected, maxVertexCount, out ConvexHullCore.Result rebuilt) ? rebuilt : source;
        }
    }
}
