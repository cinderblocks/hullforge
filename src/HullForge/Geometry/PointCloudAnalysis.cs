using System;
using System.Numerics;

namespace HullForge.Geometry
{
    /// <summary>
    /// Tests how much of 3D space a set of points actually occupies: a point, a line, a plane, or a
    /// genuine volume. Used to reject degenerate input before it reaches a hull builder or a voxelizer.
    /// </summary>
    internal static class PointCloudAnalysis
    {
        /// <summary>
        /// How many dimensions <paramref name="points"/> spans: 0 (coincident), 1 (collinear),
        /// 2 (coplanar) or 3 (a genuine volume). <paramref name="relativeTolerance"/> is applied to the
        /// largest eigenvalue of the covariance matrix: a smaller eigenvalue below that fraction of the
        /// largest is treated as zero.
        /// </summary>
        public static int Rank(ReadOnlySpan<Vector3> points, double relativeTolerance = 1e-9)
        {
            if (points.Length == 0)
            {
                return 0;
            }

            Vec3d centroid = default;
            for (int i = 0; i < points.Length; i++)
            {
                centroid += Vec3d.FromSingle(points[i]);
            }

            centroid /= points.Length;

            double xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vec3d d = Vec3d.FromSingle(points[i]) - centroid;
                xx += d.X * d.X;
                yy += d.Y * d.Y;
                zz += d.Z * d.Z;
                xy += d.X * d.Y;
                xz += d.X * d.Z;
                yz += d.Y * d.Z;
            }

            var (e0, e1, e2) = SymmetricEigenvalues(xx, yy, zz, xy, xz, yz);

            double largest = Math.Max(e0, Math.Max(e1, Math.Max(e2, 0)));
            if (largest <= 0)
            {
                return 0;
            }

            double threshold = largest * relativeTolerance;
            int rank = 0;
            if (e0 > threshold) rank++;
            if (e1 > threshold) rank++;
            if (e2 > threshold) rank++;
            return rank;
        }

        /// <summary>
        /// Closed-form eigenvalues of the symmetric 3x3 matrix
        /// [[xx,xy,xz],[xy,yy,yz],[xz,yz,zz]] (Smith's trigonometric method). Not ordered.
        /// </summary>
        internal static (double A, double B, double C) SymmetricEigenvalues(
            double xx, double yy, double zz, double xy, double xz, double yz)
        {
            double p1 = xy * xy + xz * xz + yz * yz;
            if (p1 == 0)
            {
                return (xx, yy, zz);
            }

            double q = (xx + yy + zz) / 3.0;
            double p2 = (xx - q) * (xx - q) + (yy - q) * (yy - q) + (zz - q) * (zz - q) + 2 * p1;
            double p = Math.Sqrt(p2 / 6.0);

            // B = (A - q*I) / p
            double bxx = (xx - q) / p, byy = (yy - q) / p, bzz = (zz - q) / p;
            double bxy = xy / p, bxz = xz / p, byz = yz / p;

            double detB =
                bxx * (byy * bzz - byz * byz) -
                bxy * (bxy * bzz - byz * bxz) +
                bxz * (bxy * byz - byy * bxz);

            double r = detB / 2.0;
            r = Math.Max(-1.0, Math.Min(1.0, r));

            double phi = Math.Acos(r) / 3.0;

            double eig1 = q + 2 * p * Math.Cos(phi);
            double eig3 = q + 2 * p * Math.Cos(phi + 2.0 * Math.PI / 3.0);
            double eig2 = 3 * q - eig1 - eig3;

            return (eig1, eig2, eig3);
        }
    }
}
