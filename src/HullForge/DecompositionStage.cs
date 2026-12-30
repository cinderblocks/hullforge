namespace HullForge
{
    /// <summary>A phase of the decomposition pipeline, reported through <see cref="DecompositionProgress"/>.</summary>
    public enum DecompositionStage
    {
        Voxelizing,
        BuildingInitialHull,
        SplittingHulls,
        MergingHulls,
        FinalizingResults,
    }
}
