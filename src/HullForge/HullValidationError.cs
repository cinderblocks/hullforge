namespace HullForge
{
    /// <summary>Why <see cref="ConvexHull.TryValidate"/> failed.</summary>
    public enum HullValidationError
    {
        None = 0,
        TooFewVertices,
        NotConvex,
        InconsistentWinding,
        NotClosed,
        DuplicateVertex,
        DegenerateFace,
    }
}
