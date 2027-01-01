namespace HullForge
{
    /// <summary>A progress report for one point in a decomposition run.</summary>
    public readonly struct DecompositionProgress
    {
        /// <summary>Constructs a report directly from its fields.</summary>
        public DecompositionProgress(DecompositionStage stage, double stageProgress, double overallProgress, string operation)
        {
            Stage = stage;
            StageProgress = stageProgress;
            OverallProgress = overallProgress;
            Operation = operation;
        }

        /// <summary>The phase this report came from.</summary>
        public DecompositionStage Stage { get; }

        /// <summary>0 to 100.</summary>
        public double StageProgress { get; }

        /// <summary>0 to 100.</summary>
        public double OverallProgress { get; }

        /// <summary>A short, human-readable description of what is happening right now.</summary>
        public string Operation { get; }
    }
}
