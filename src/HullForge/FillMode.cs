namespace HullForge
{
    /// <summary>How the voxelizer classifies the interior of the input mesh.</summary>
    public enum FillMode
    {
        /// <summary>Flood-fills from outside the voxel grid; the usual choice for a closed mesh.</summary>
        FloodFill,

        /// <summary>Only the voxels the surface touches are kept; the interior is not filled.</summary>
        SurfaceOnly,

        /// <summary>Classifies each voxel by ray casts against the surface; tolerates holes and self-intersection.</summary>
        Raycast,
    }
}
