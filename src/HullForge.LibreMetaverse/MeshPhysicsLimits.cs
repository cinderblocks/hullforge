namespace HullForge.LibreMetaverse
{
    /// <summary>The grid's hard limits on a physics_convex block, from the mesh asset format.</summary>
    public static class MeshPhysicsLimits
    {
        /// <summary>HullList is one byte per hull.</summary>
        public const int MaxHulls = 256;

        /// <summary>A hull's point count is stored in one byte, where 0 means 256.</summary>
        public const int MaxVerticesPerHull = 256;

        /// <summary>The viewer discards a hull with fewer unique points than this.</summary>
        public const int MinVerticesPerHull = 4;
    }
}
