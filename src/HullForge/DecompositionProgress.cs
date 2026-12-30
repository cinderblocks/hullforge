namespace HullForge
{
    /// <summary>A progress report for one point in a decomposition run.</summary>
    public readonly struct DecompositionProgress
    {
        public DecompositionProgress(DecompositionStage stage, double stageProgress, double overallProgress, string operation)
        {
            Stage = stage;
            StageProgress = stageProgress;
            OverallProgress = overallProgress;
            Operation = operation;
        }

        public DecompositionStage Stage { get; }

        /// <summary>0 to 100.</summary>
        public double StageProgress { get; }

        /// <summary>0 to 100.</summary>
        public double OverallProgress { get; }

        public string Operation { get; }
    }
}
