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
        /// A triangle with sides a, b is degenerate when 4*area^2 &lt;= min(2e-4, shortestBoundsSide * DegenerateAreaFactor).
        /// </summary>
        public double DegenerateAreaFactor { get; init; } = 2e-6;

        /// <summary>Weld vertices at identical positions and report how many were merged.</summary>
        public bool WeldVertices { get; init; } = true;

        /// <summary>Throw <see cref="MeshValidationException"/> on an out-of-range index instead of attempting repair.</summary>
        public bool ValidateIndices { get; init; } = true;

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
