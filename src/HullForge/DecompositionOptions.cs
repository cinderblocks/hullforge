using System;
using HullForge.Geometry;

namespace HullForge
{
    /// <summary>Tuning parameters for <see cref="IConvexDecomposer"/>. These are V-HACD's own parameters, not a Second Life UI's.</summary>
    public sealed record DecompositionOptions
    {
        /// <summary>The decomposition's merge phase reduces toward this count; never fewer than 1.</summary>
        public int MaxHulls { get; init; } = 64;

        /// <summary>Each output hull is capped to this many vertices.</summary>
        public int MaxVerticesPerHull { get; init; } = 64;

        /// <summary>The voxel budget. Higher resolves finer detail at a higher cost.</summary>
        public int Resolution { get; init; } = 400_000;

        /// <summary>A hull split stops once its volume is within this percentage of its voxels' volume.</summary>
        public double MinVolumeErrorPercent { get; init; } = 1.0;

        /// <summary>The recursive voxel split never goes deeper than this.</summary>
        public int MaxRecursionDepth { get; init; } = 10;

        /// <summary>Project each final hull's vertices onto the nearest source-mesh point within one voxel.</summary>
        public bool ShrinkWrap { get; init; } = true;

        /// <summary>How the voxelizer classifies the interior of the input mesh.</summary>
        public FillMode FillMode { get; init; } = FillMode.FloodFill;

        /// <summary>A voxel patch below this edge length on every axis is never split further.</summary>
        public int MinEdgeLength { get; init; } = 2;

        /// <summary>Search for the lowest-concavity split plane instead of always splitting at the midpoint.</summary>
        public bool FindBestPlane { get; init; }

        /// <summary>0 means one worker per processor; 1 forces single-threaded execution.</summary>
        public int MaxDegreeOfParallelism { get; init; }

        /// <summary>How the input mesh is validated and repaired before decomposition.</summary>
        public MeshRepairOptions Repair { get; init; } = MeshRepairOptions.Default;

        /// <summary>The options used when a caller passes none.</summary>
        public static DecompositionOptions Default { get; } = new();

        /// <summary>Throws <see cref="ArgumentOutOfRangeException"/> naming the first field out of range.</summary>
        public void Validate()
        {
            if (MaxHulls < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxHulls), MaxHulls, "Must be at least 1.");
            }

            if (MaxVerticesPerHull < 4)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxVerticesPerHull), MaxVerticesPerHull, "A hull needs at least 4 vertices.");
            }

            if (Resolution < 1_000)
            {
                throw new ArgumentOutOfRangeException(nameof(Resolution), Resolution, "Must be at least 1000 voxels.");
            }

            // The voxelizer's grid dimension is roughly 1.5 * Resolution^0.33 on the longest axis; this
            // bound keeps that comfortably under ~700 per axis even for a thin, elongated mesh (where
            // the other two axes approach the same count), well clear of where the voxel grid's flat
            // array would risk .NET's single-object size limit. The real Second Life presets top out at
            // 2,000,000 (Maximum), so this leaves generous headroom for a general .NET caller.
            if (Resolution > 100_000_000)
            {
                throw new ArgumentOutOfRangeException(nameof(Resolution), Resolution, "Must be at most 100,000,000 voxels.");
            }

            if (MinVolumeErrorPercent < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(MinVolumeErrorPercent), MinVolumeErrorPercent, "Must not be negative.");
            }

            if (MaxRecursionDepth < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxRecursionDepth), MaxRecursionDepth, "Must be at least 1.");
            }

            if (MinEdgeLength < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(MinEdgeLength), MinEdgeLength, "Must be at least 1.");
            }

            if (MaxDegreeOfParallelism < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxDegreeOfParallelism), MaxDegreeOfParallelism, "Must not be negative; 0 means use all processors.");
            }

            if (Repair is null)
            {
                throw new ArgumentOutOfRangeException(nameof(Repair), Repair, "Must not be null.");
            }
        }
    }
}
