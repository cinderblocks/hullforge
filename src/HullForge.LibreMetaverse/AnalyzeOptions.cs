namespace HullForge.LibreMetaverse
{
    /// <summary>
    /// The controls the open-source Second Life viewer's Analyze panel exposes, one to one. See
    /// docs/DESIGN.md section 4.2 for how <see cref="FromHavokStyle"/> maps the official viewer's
    /// Havok-only controls onto these, and where that mapping is only approximate.
    /// </summary>
    public sealed record AnalyzeOptions
    {
        public FillMode FillMode { get; init; } = FillMode.FloodFill;

        public VoxelResolution Resolution { get; init; } = VoxelResolution.Normal;

        public int MaxHulls { get; init; } = 8;

        public int MaxVerticesPerHull { get; init; } = 32;

        public double ErrorTolerancePercent { get; init; } = 1.0;

        public static AnalyzeOptions Default { get; } = new();

        /// <summary>Expresses the official viewer's Method/Quality/Close Holes controls in these terms.</summary>
        public static AnalyzeOptions FromHavokStyle(HavokMethod method, HavokQuality quality, bool closeHoles)
        {
            var fillMode = closeHoles
                ? FillMode.Raycast
                : method switch
                {
                    HavokMethod.Surface => FillMode.SurfaceOnly,
                    HavokMethod.Wrap => FillMode.Raycast,
                    _ => FillMode.FloodFill,
                };

            return Default with
            {
                FillMode = fillMode,
                Resolution = quality == HavokQuality.High ? VoxelResolution.High : VoxelResolution.Low,
            };
        }
    }
}
