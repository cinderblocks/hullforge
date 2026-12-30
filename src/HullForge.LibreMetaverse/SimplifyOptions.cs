namespace HullForge.LibreMetaverse
{
    /// <summary>How <see cref="PhysicsShapes.Simplify"/> reduces a hull set, mirroring the Second Life viewer's Simplify panel.</summary>
    public enum SimplifyMethod
    {
        RetainPercent,
        DetailScale,
    }

    public sealed record SimplifyOptions
    {
        public SimplifyMethod Method { get; init; } = SimplifyMethod.RetainPercent;

        /// <summary>0 to 1; the fraction of hulls to keep. 0 collapses to a single hull.</summary>
        public double RetainPercent { get; init; } = 1.0;

        /// <summary>Hulls are merged while their concavity stays at or below this fraction of the mesh's volume.</summary>
        public double DetailScale { get; init; } = 0.1;

        public static SimplifyOptions Default { get; } = new();
    }
}
