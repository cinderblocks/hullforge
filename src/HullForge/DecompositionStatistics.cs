using System;
using System.Collections.Generic;

namespace HullForge
{
    /// <summary>Measurements from one decomposition run.</summary>
    public sealed class DecompositionStatistics
    {
        public DecompositionStatistics(
            int inputTriangleCount,
            int voxelGridDimensionX,
            int voxelGridDimensionY,
            int voxelGridDimensionZ,
            int hullCountBeforeMerge,
            double volumeErrorPercent,
            IReadOnlyDictionary<DecompositionStage, TimeSpan> elapsedByStage)
        {
            InputTriangleCount = inputTriangleCount;
            VoxelGridDimensionX = voxelGridDimensionX;
            VoxelGridDimensionY = voxelGridDimensionY;
            VoxelGridDimensionZ = voxelGridDimensionZ;
            HullCountBeforeMerge = hullCountBeforeMerge;
            VolumeErrorPercent = volumeErrorPercent;
            ElapsedByStage = elapsedByStage;
        }

        public int InputTriangleCount { get; }

        public int VoxelGridDimensionX { get; }

        public int VoxelGridDimensionY { get; }

        public int VoxelGridDimensionZ { get; }

        /// <summary>Hull count before the merge phase reduced it toward <see cref="DecompositionOptions.MaxHulls"/>.</summary>
        public int HullCountBeforeMerge { get; }

        /// <summary>|hullVolume - meshVolume| / meshVolume * 100, for the final hull set.</summary>
        public double VolumeErrorPercent { get; }

        public IReadOnlyDictionary<DecompositionStage, TimeSpan> ElapsedByStage { get; }
    }
}
