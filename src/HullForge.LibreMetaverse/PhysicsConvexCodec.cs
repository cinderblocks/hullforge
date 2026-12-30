using System;
using LibreMetaverse.StructuredData;

namespace HullForge.LibreMetaverse
{
    /// <summary>Encodes and decodes a mesh asset's physics_convex block: Min/Max, BoundingVerts, HullList, Positions.</summary>
    public static class PhysicsConvexCodec
    {
        public static OSDMap Encode(PhysicsDecomposition decomposition)
        {
            throw new NotImplementedException("Implemented in milestone M9.");
        }

        public static PhysicsDecomposition Decode(OSDMap block)
        {
            throw new NotImplementedException("Implemented in milestone M9.");
        }

        /// <summary>Replaces the physics_convex part of a mesh asset and recomputes the header's part offsets.</summary>
        public static byte[] ReplaceInAsset(byte[] meshAsset, OSDMap physicsConvex)
        {
            throw new NotImplementedException("Implemented in milestone M9.");
        }
    }
}
