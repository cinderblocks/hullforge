namespace HullForge.LibreMetaverse
{
    /// <summary>The controls the open-source Second Life viewer's Analyze panel exposes, one to one.</summary>
    public sealed record AnalyzeOptions
    {
        /// <summary>How the voxelizer classifies the interior of the input mesh.</summary>
        public FillMode FillMode { get; init; } = FillMode.FloodFill;

        /// <summary>The voxel budget, as one of the viewer's six named presets.</summary>
        public VoxelResolution Resolution { get; init; } = VoxelResolution.Normal;

        /// <summary>The decomposition's merge phase reduces toward this count.</summary>
        public int MaxHulls { get; init; } = 8;

        /// <summary>Each output hull is capped to this many vertices.</summary>
        public int MaxVerticesPerHull { get; init; } = 32;

        /// <summary>A hull split stops once its volume is within this percentage of its voxels' volume.</summary>
        public double ErrorTolerancePercent { get; init; } = 1.0;

        /// <summary>The options used when a caller passes none: the viewer's own Analyze panel defaults.</summary>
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
