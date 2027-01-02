namespace HullForge.LibreMetaverse
{
    /// <summary>How <see cref="PhysicsShapes.Simplify"/> reduces a hull set, mirroring the Second Life viewer's Simplify panel.</summary>
    public enum SimplifyMethod
    {
        /// <summary>Merge down to a fraction of the current hull count, cheapest merges first.</summary>
        RetainPercent,

        /// <summary>Merge any pair whose concavity stays within a fraction of the mesh's volume.</summary>
        DetailScale,
    }

    /// <summary>How <see cref="PhysicsShapes.Simplify"/> reduces a hull set, mirroring the Second Life viewer's Simplify panel.</summary>
    /// <remarks>
    /// Two of the Havok panel's Simplify controls have no equivalent here, by design, not omission: the
    /// official viewer's "Method = Better Detail" is not distinguished from plain Detail (both map to
    /// <see cref="SimplifyMethod.DetailScale"/> - nothing in this merge formulation corresponds to a
    /// separate "better" variant), and "Passes" (Combine Quality) is not offered at all, since a repeated
    /// merge over an already-reduced set is idempotent: running the same <see cref="DetailScale"/> or
    /// <see cref="RetainPercent"/> twice changes nothing the first pass didn't already settle.
    /// </remarks>
    public sealed record SimplifyOptions
    {
        /// <summary>Which of <see cref="RetainPercent"/> or <see cref="DetailScale"/> governs the merge.</summary>
        public SimplifyMethod Method { get; init; } = SimplifyMethod.RetainPercent;

        /// <summary>0 to 1; the fraction of hulls to keep. 0 collapses to a single hull.</summary>
        public double RetainPercent { get; init; } = 1.0;

        /// <summary>Hulls are merged while their concavity stays at or below this fraction of the mesh's volume.</summary>
        public double DetailScale { get; init; } = 0.1;

        /// <summary>The options used when a caller passes none.</summary>
        public static SimplifyOptions Default { get; } = new();
    }
}
