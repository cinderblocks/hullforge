using System.Numerics;

namespace HullForge
{
    /// <summary>Axis-aligned bounding box.</summary>
    public readonly struct BoundingBox
    {
        public BoundingBox(Vector3 min, Vector3 max)
        {
            Min = min;
            Max = max;
        }

        public Vector3 Min { get; }

        public Vector3 Max { get; }

        public Vector3 Size => Max - Min;

        public Vector3 Center => (Min + Max) * 0.5f;

        public static BoundingBox FromPoints(System.ReadOnlySpan<Vector3> points)
        {
            if (points.Length == 0)
            {
                return new BoundingBox(Vector3.Zero, Vector3.Zero);
            }

            Vector3 min = points[0];
            Vector3 max = points[0];
            for (int i = 1; i < points.Length; i++)
            {
                min = Vector3.Min(min, points[i]);
                max = Vector3.Max(max, points[i]);
            }

            return new BoundingBox(min, max);
        }
    }
}
