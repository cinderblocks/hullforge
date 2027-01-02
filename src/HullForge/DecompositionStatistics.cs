using System;
using System.Collections.Generic;

namespace HullForge
{
    /// <summary>Measurements from one decomposition run.</summary>
    public sealed class DecompositionStatistics
    {
        /// <summary>Constructs a statistics record directly from its fields.</summary>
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

        /// <summary>Triangle count of the (repaired) input mesh.</summary>
        public int InputTriangleCount { get; }

        /// <summary>The voxel grid's size on the X axis.</summary>
        public int VoxelGridDimensionX { get; }

        /// <summary>The voxel grid's size on the Y axis.</summary>
        public int VoxelGridDimensionY { get; }

        /// <summary>The voxel grid's size on the Z axis.</summary>
        public int VoxelGridDimensionZ { get; }

        /// <summary>Hull count before the merge phase reduced it toward <see cref="DecompositionOptions.MaxHulls"/>.</summary>
        public int HullCountBeforeMerge { get; }

        /// <summary>How far the hull set's total volume is from the mesh volume's magnitude, as a percentage of that magnitude. Never negative, and unaffected by the input mesh's winding.</summary>
        public double VolumeErrorPercent { get; }

        /// <summary>Wall-clock time spent in each <see cref="DecompositionStage"/>.</summary>
        public IReadOnlyDictionary<DecompositionStage, TimeSpan> ElapsedByStage { get; }
    }
}
