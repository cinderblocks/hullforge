namespace HullForge
{
    /// <summary>A phase of the decomposition pipeline, reported through <see cref="DecompositionProgress"/>.</summary>
    public enum DecompositionStage
    {
        /// <summary>Converting the input mesh into a voxel grid.</summary>
        Voxelizing,

        /// <summary>Building the convex hull of the whole voxel grid, before any split.</summary>
        BuildingInitialHull,

        /// <summary>Recursively splitting voxel patches into convex pieces.</summary>
        SplittingHulls,

        /// <summary>Merging pieces together until at most <see cref="DecompositionOptions.MaxHulls"/> remain.</summary>
        MergingHulls,

        /// <summary>Shrink-wrapping and rescaling each output hull back into the caller's own coordinates.</summary>
        FinalizingResults,
    }
}
