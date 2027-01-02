using System;
using System.Collections.Generic;
using System.Numerics;

namespace HullForge.Benchmarks
{
    /// <summary>
    /// Self-contained mesh generators for the three shapes DESIGN.md section 7.6 names for
    /// benchmarking (box, torus, a ~65k-vertex sphere). Deliberately not shared with
    /// <c>tests/HullForge.Tests/Fixtures/MeshFixtures.cs</c> - that type is internal to its own
    /// assembly, and this project otherwise has no reason to reference the test project - so the
    /// same small amount of geometry (box corners, a UV-sphere ring walk, a torus parametrization)
    /// is written fresh here rather than shared.
    /// </summary>
    internal static class BenchmarkFixtures
    {
        public static TriangleMesh Box()
        {
            var positions = new List<Vector3>();
            var indices = new List<int>();

            int Corner(int sx, int sy, int sz)
            {
                positions.Add(new Vector3(sx, sy, sz));
                return positions.Count - 1;
            }

            int n000 = Corner(-1, -1, -1), n100 = Corner(1, -1, -1), n010 = Corner(-1, 1, -1), n110 = Corner(1, 1, -1);
            int n001 = Corner(-1, -1, 1), n101 = Corner(1, -1, 1), n011 = Corner(-1, 1, 1), n111 = Corner(1, 1, 1);

            void Quad(int a, int b, int c, int d)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(a); indices.Add(c); indices.Add(d);
            }

            Quad(n100, n110, n111, n101);
            Quad(n001, n011, n010, n000);
            Quad(n010, n011, n111, n110);
            Quad(n000, n100, n101, n001);
            Quad(n001, n101, n111, n011);
            Quad(n000, n010, n110, n100);

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }

        public static TriangleMesh Torus(float majorRadius = 2f, float minorRadius = 0.5f, int majorSegments = 24, int minorSegments = 12)
        {
            var positions = new List<Vector3>();
            var indices = new List<int>();
            var grid = new int[majorSegments][];

            for (int i = 0; i < majorSegments; i++)
            {
                grid[i] = new int[minorSegments];
                double theta = 2 * Math.PI * i / majorSegments;
                for (int j = 0; j < minorSegments; j++)
                {
                    double phi = 2 * Math.PI * j / minorSegments;
                    double ringRadius = majorRadius + minorRadius * Math.Cos(phi);
                    double z = minorRadius * Math.Sin(phi);
                    positions.Add(new Vector3(
                        (float)(ringRadius * Math.Cos(theta)),
                        (float)(ringRadius * Math.Sin(theta)),
                        (float)z));
                    grid[i][j] = positions.Count - 1;
                }
            }

            for (int i = 0; i < majorSegments; i++)
            {
                int iNext = (i + 1) % majorSegments;
                for (int j = 0; j < minorSegments; j++)
                {
                    int jNext = (j + 1) % minorSegments;
                    int a = grid[i][j], b = grid[iNext][j], c = grid[iNext][jNext], d = grid[i][jNext];
                    indices.Add(a); indices.Add(b); indices.Add(c);
                    indices.Add(a); indices.Add(c); indices.Add(d);
                }
            }

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }

        /// <summary>A UV sphere with roughly 65000 vertices (256x256 segments), matching the fixture <c>VhacdDecomposer</c>'s own tests use for performance-sensitive cases.</summary>
        public static TriangleMesh SphereHighRes(int latitudeSegments = 256, int longitudeSegments = 256, float radius = 10f)
        {
            var positions = new List<Vector3>();
            var indices = new List<int>();
            var rings = new List<int[]>();

            for (int lat = 1; lat < latitudeSegments; lat++)
            {
                double polarAngle = Math.PI * lat / latitudeSegments;
                double ringRadius = radius * Math.Sin(polarAngle);
                double z = radius * Math.Cos(polarAngle);

                var ring = new int[longitudeSegments];
                for (int lon = 0; lon < longitudeSegments; lon++)
                {
                    double azimuth = 2 * Math.PI * lon / longitudeSegments;
                    positions.Add(new Vector3(
                        (float)(ringRadius * Math.Cos(azimuth)),
                        (float)(ringRadius * Math.Sin(azimuth)),
                        (float)z));
                    ring[lon] = positions.Count - 1;
                }

                rings.Add(ring);
            }

            positions.Add(new Vector3(0, 0, radius));
            int northPole = positions.Count - 1;
            positions.Add(new Vector3(0, 0, -radius));
            int southPole = positions.Count - 1;

            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                int lonNext = (lon + 1) % longitudeSegments;
                indices.Add(northPole); indices.Add(rings[0][lon]); indices.Add(rings[0][lonNext]);
            }

            for (int band = 0; band < rings.Count - 1; band++)
            {
                int[] upperRing = rings[band], lowerRing = rings[band + 1];
                for (int lon = 0; lon < longitudeSegments; lon++)
                {
                    int lonNext = (lon + 1) % longitudeSegments;
                    indices.Add(lowerRing[lon]); indices.Add(lowerRing[lonNext]); indices.Add(upperRing[lonNext]);
                    indices.Add(lowerRing[lon]); indices.Add(upperRing[lonNext]); indices.Add(upperRing[lon]);
                }
            }

            int[] lastRing = rings[rings.Count - 1];
            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                int lonNext = (lon + 1) % longitudeSegments;
                indices.Add(southPole); indices.Add(lastRing[lonNext]); indices.Add(lastRing[lon]);
            }

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }
    }
}
