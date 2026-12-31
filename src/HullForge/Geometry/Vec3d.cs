using System;
using System.Numerics;

namespace HullForge.Geometry
{
    /// <summary>
    /// A double-precision 3-vector for internal geometry work. The public API is float
    /// (<see cref="System.Numerics.Vector3"/>); conversion to and from double happens once at
    /// each boundary, and every computation in between stays in double.
    /// </summary>
    internal readonly struct Vec3d
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Z;

        public Vec3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public Vec3d(double broadcast) : this(broadcast, broadcast, broadcast)
        {
        }

        public static Vec3d FromSingle(Vector3 v) => new(v.X, v.Y, v.Z);

        public Vector3 ToSingle() => new((float)X, (float)Y, (float)Z);

        public double this[int axis] => axis switch
        {
            0 => X,
            1 => Y,
            _ => Z,
        };

        public static Vec3d CWiseMin(Vec3d a, Vec3d b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));

        public static Vec3d CWiseMax(Vec3d a, Vec3d b) => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));

        public static Vec3d CWiseMul(Vec3d a, Vec3d b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);

        /// <summary>0, 1 or 2 for whichever of X, Y, Z is largest; ties favor the lower axis index.</summary>
        public int LongestAxis()
        {
            int axis = 0;
            double max = X;
            if (Y > max) { axis = 1; max = Y; }
            if (Z > max) { axis = 2; }
            return axis;
        }

        /// <summary>The largest of X, Y, Z (no absolute value), and which axis it came from; ties favor the lower axis index.</summary>
        public double MaxCoeff(out int axis)
        {
            axis = 0;
            double max = X;
            if (Y > max) { axis = 1; max = Y; }
            if (Z > max) { axis = 2; max = Z; }
            return max;
        }

        public static Vec3d operator +(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static Vec3d operator -(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static Vec3d operator *(Vec3d a, double s) => new(a.X * s, a.Y * s, a.Z * s);

        public static Vec3d operator /(Vec3d a, double s) => new(a.X / s, a.Y / s, a.Z / s);

        public static double Dot(Vec3d a, Vec3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vec3d Cross(Vec3d a, Vec3d b) => new(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);

        public double LengthSquared => Dot(this, this);

        public double Length => Math.Sqrt(LengthSquared);
    }
}
