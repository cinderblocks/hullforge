namespace HullForge
{
    /// <summary>Why <see cref="ConvexHull.TryValidate"/> failed.</summary>
    public enum HullValidationError
    {
        /// <summary>The hull is valid.</summary>
        None = 0,

        /// <summary>Fewer than 4 vertices, or fewer than 12 indices.</summary>
        TooFewVertices,

        /// <summary>Some vertex lies outside at least one face's plane, or the Euler characteristic is not 2.</summary>
        NotConvex,

        /// <summary>A triangle winds clockwise as seen from outside, or the signed volume is not positive.</summary>
        InconsistentWinding,

        /// <summary>Some directed edge is not matched by its reverse exactly once.</summary>
        NotClosed,

        /// <summary>Two vertices share the same position.</summary>
        DuplicateVertex,

        /// <summary>A triangle's three vertices are coincident or collinear.</summary>
        DegenerateFace,
    }
}
