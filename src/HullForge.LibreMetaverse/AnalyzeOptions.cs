namespace HullForge.LibreMetaverse
{
    /// <summary>The controls the open-source Second Life viewer's Analyze panel exposes, one to one.</summary>
    public sealed record AnalyzeOptions
    {
        public FillMode FillMode { get; init; } = FillMode.FloodFill;

        public VoxelResolution Resolution { get; init; } = VoxelResolution.Normal;

        public int MaxHulls { get; init; } = 8;

        public int MaxVerticesPerHull { get; init; } = 32;

        public double ErrorTolerancePercent { get; init; } = 1.0;

        public static AnalyzeOptions Default { get; } = new();

        /// <summary>
        /// Expresses the official (Havok) viewer's Method/Quality/Close Holes controls in these terms: Solid
        /// maps to flood fill, Surface to surface-only, Wrap to raycast fill; Close Holes forces raycast fill
        /// regardless of method; Preview quality maps to low resolution, High quality to high resolution. The
        /// mapping is approximate - Havok's own "combining and overlap reduction" quality setting and its
        /// coplanar-triangle smoothing have no equivalent in a voxel-based decomposer and are not represented.
        /// </summary>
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
