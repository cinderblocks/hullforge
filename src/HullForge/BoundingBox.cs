using System.Numerics;

namespace HullForge
{
    /// <summary>Axis-aligned bounding box.</summary>
    public readonly struct BoundingBox
    {
        /// <summary>Constructs a box directly from its corners. No validation: <paramref name="min"/> is not checked against <paramref name="max"/>.</summary>
        public BoundingBox(Vector3 min, Vector3 max)
        {
            Min = min;
            Max = max;
        }

        /// <summary>The lower corner.</summary>
        public Vector3 Min { get; }

        /// <summary>The upper corner.</summary>
        public Vector3 Max { get; }

        /// <summary><see cref="Max"/> minus <see cref="Min"/>.</summary>
        public Vector3 Size => Max - Min;

        /// <summary>The midpoint of <see cref="Min"/> and <see cref="Max"/>.</summary>
        public Vector3 Center => (Min + Max) * 0.5f;

        /// <summary>The smallest box containing every point; the zero box when <paramref name="points"/> is empty.</summary>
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
