namespace HullForge.Geometry
{
    /// <summary>How <see cref="MeshValidator.Repair"/> handles problems found in an input mesh.</summary>
    public sealed record MeshRepairOptions
    {
        /// <summary>Drop triangles touching a NaN or infinite vertex instead of throwing.</summary>
        public bool RemoveNonFinite { get; init; } = true;

        /// <summary>Drop triangles below the degenerate-area threshold instead of throwing.</summary>
        public bool RemoveDegenerateTriangles { get; init; } = true;

        /// <summary>
        /// A triangle is degenerate when its area is at most this fraction of its own longest edge
        /// squared: area &lt;= DegenerateAreaFactor * longestEdge^2. Scale-invariant per triangle, so
        /// the same default catches slivers whether the mesh is a millimeter or a kilometer across.
        /// (The Second Life viewer's own filter instead compares against a fixed absolute constant,
        /// which only holds together because every prim sits in a narrow, known size range; that
        /// is Second-Life-specific behavior and belongs in the LibreMetaverse adapter, not here.)
        /// </summary>
        public double DegenerateAreaFactor { get; init; } = 1e-6;

        /// <summary>Weld vertices at identical positions and report how many were merged.</summary>
        public bool WeldVertices { get; init; } = true;

        /// <summary>
        /// Check every index against the position count. There is no repair for an out-of-range
        /// index - it is corrupt input, not a geometry quality issue - so the check always throws
        /// <see cref="MeshValidationException"/> when it finds one; setting this to false only skips
        /// the check, trusting the caller that every index is already in range.
        /// </summary>
        public bool ValidateIndices { get; init; } = true;

        /// <summary>The options used when a caller passes none.</summary>
        public static MeshRepairOptions Default { get; } = new();

        /// <summary>Any problem throws; nothing is silently repaired.</summary>
        public static MeshRepairOptions None { get; } = new()
        {
            RemoveNonFinite = false,
            RemoveDegenerateTriangles = false,
            WeldVertices = false,
            ValidateIndices = true,
        };
    }
}
