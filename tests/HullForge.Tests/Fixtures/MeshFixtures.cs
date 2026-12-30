using System;
using System.Collections.Generic;
using System.Numerics;

namespace HullForge.Tests.Fixtures
{
    /// <summary>Generated test meshes covering the shapes HullForge's geometry code needs to handle.</summary>
    internal static class MeshFixtures
    {
        public static TriangleMesh Box(Vector3? halfExtents = null, Vector3? center = null)
        {
            var builder = new MeshBuilder();
            AddBox(builder, halfExtents ?? new Vector3(1, 1, 1), center ?? Vector3.Zero);
            return builder.Build();
        }

        /// <summary>A box with one axis much smaller than the other two, but still a genuine (nonzero) thickness.</summary>
        public static TriangleMesh ThinPlate() => Box(new Vector3(5, 5, 0.01f));

        /// <summary>Exactly zero thickness: two triangles in the Z=0 plane, not a closed solid. Used to exercise the flat/degenerate-input path.</summary>
        public static TriangleMesh FlatSquare()
        {
            Vector3[] positions =
            {
                new(-1, -1, 0), new(1, -1, 0), new(1, 1, 0), new(-1, 1, 0),
            };
            int[] indices = { 0, 1, 2, 0, 2, 3 };
            return new TriangleMesh(positions, indices);
        }

        public static TriangleMesh TwoDisjointBoxes()
        {
            var builder = new MeshBuilder();
            AddBox(builder, new Vector3(1, 1, 1), new Vector3(-5, 0, 0));
            AddBox(builder, new Vector3(1, 1, 1), new Vector3(5, 0, 0));
            return builder.Build();
        }

        public static TriangleMesh StairSteps(int stepCount = 4)
        {
            var builder = new MeshBuilder();
            for (int i = 0; i < stepCount; i++)
            {
                float stepHalfX = 1f;
                float stepHalfY = 1f;
                float stepHeight = 0.5f;
                var halfExtents = new Vector3(stepHalfX, stepHalfY, stepHeight * (i + 1) / 2f);
                var center = new Vector3(i * 2 * stepHalfX, 0, halfExtents.Z);
                AddBox(builder, halfExtents, center);
            }

            return builder.Build();
        }

        public static TriangleMesh Sphere(int latitudeSegments = 12, int longitudeSegments = 16, float radius = 1f)
        {
            var builder = new MeshBuilder();
            AddSphere(builder, latitudeSegments, longitudeSegments, radius, Vector3.Zero);
            return builder.Build();
        }

        /// <summary>A sphere with roughly 65000 vertices, for performance-sensitive tests.</summary>
        public static TriangleMesh SphereHighRes() => Sphere(latitudeSegments: 256, longitudeSegments: 256, radius: 10f);

        /// <summary>The upper half of a UV sphere only: has a boundary at the equator, not a closed mesh.</summary>
        public static TriangleMesh OpenHemisphere(int latitudeSegments = 12, int longitudeSegments = 16, float radius = 1f)
        {
            var builder = new MeshBuilder();
            var rings = BuildLatitudeRings(builder, latitudeSegments, longitudeSegments, radius, Vector3.Zero);

            // North pole cap plus every band down to (not including) the equator.
            int northPole = builder.AddVertex(new Vector3(0, 0, radius));
            int upperBands = latitudeSegments / 2;
            AddPoleCap(builder, northPole, rings[0], longitudeSegments, atNorthPole: true);
            for (int band = 0; band < upperBands - 1; band++)
            {
                AddBand(builder, rings[band], rings[band + 1], longitudeSegments);
            }

            return builder.Build(fixOutwardWinding: false);
        }

        public static TriangleMesh Torus(float majorRadius = 2f, float minorRadius = 0.5f, int majorSegments = 24, int minorSegments = 12)
        {
            var builder = new MeshBuilder();
            var grid = new int[majorSegments][];
            for (int i = 0; i < majorSegments; i++)
            {
                grid[i] = new int[minorSegments];
                double theta = 2 * Math.PI * i / majorSegments;
                for (int j = 0; j < minorSegments; j++)
                {
                    double phi = 2 * Math.PI * j / minorSegments;
                    double ringX = majorRadius + minorRadius * Math.Cos(phi);
                    double z = minorRadius * Math.Sin(phi);
                    var p = new Vector3(
                        (float)(ringX * Math.Cos(theta)),
                        (float)(ringX * Math.Sin(theta)),
                        (float)z);
                    grid[i][j] = builder.AddVertex(p);
                }
            }

            for (int i = 0; i < majorSegments; i++)
            {
                int iNext = (i + 1) % majorSegments;
                for (int j = 0; j < minorSegments; j++)
                {
                    int jNext = (j + 1) % minorSegments;
                    builder.AddQuad(grid[i][j], grid[iNext][j], grid[iNext][jNext], grid[i][jNext]);
                }
            }

            return builder.Build();
        }

        public static TriangleMesh HollowCylinder(float innerRadius = 0.5f, float outerRadius = 1f, float height = 2f, int segments = 24)
        {
            var outer = new Vector2[segments];
            var inner = new Vector2[segments];
            for (int i = 0; i < segments; i++)
            {
                double angle = 2 * Math.PI * i / segments;
                var dir = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
                outer[i] = dir * outerRadius;
                inner[i] = dir * innerRadius;
            }

            var builder = new MeshBuilder();
            AddAnnulusExtrusion(builder, outer, inner, -height / 2f, height / 2f);
            return builder.Build();
        }

        public static TriangleMesh BoxWithHole(float outerHalfX = 2f, float outerHalfY = 2f, float holeHalfX = 0.75f, float holeHalfY = 0.75f, float height = 1f)
        {
            Vector2[] directions = { new(-1, -1), new(1, -1), new(1, 1), new(-1, 1) };
            var outer = new Vector2[4];
            var inner = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                outer[i] = new Vector2(directions[i].X * outerHalfX, directions[i].Y * outerHalfY);
                inner[i] = new Vector2(directions[i].X * holeHalfX, directions[i].Y * holeHalfY);
            }

            var builder = new MeshBuilder();
            AddAnnulusExtrusion(builder, outer, inner, -height / 2f, height / 2f);
            return builder.Build();
        }

        /// <summary>A non-convex L-shaped solid: a 2x2x1 block with a 1x1x1 notch removed from one top corner.</summary>
        public static TriangleMesh LBracket(float height = 1f)
        {
            // CCW from above: (0,0) (2,0) (2,1) (1,1) (1,2) (0,2) - area 3, the L-shape.
            Vector2[] profile =
            {
                new(0, 0), new(2, 0), new(2, 1), new(1, 1), new(1, 2), new(0, 2),
            };

            var builder = new MeshBuilder();
            float zBottom = -height / 2f, zTop = height / 2f;
            var bottom = AddRing(builder, profile, zBottom);
            var top = AddRing(builder, profile, zTop);
            AddSideWalls(builder, bottom, top);

            // Vertex 0 can see every other vertex of this particular hexagon, so a fan from it is valid.
            AddFan(builder, top, apex: 0, reversed: false);
            AddFan(builder, bottom, apex: 0, reversed: true);

            return builder.Build();
        }

        /// <summary>A non-convex U-shaped (channel) solid: two legs joined by a base, open at the top.</summary>
        public static TriangleMesh UChannel(float height = 1f)
        {
            // CCW from above, the outline of a capital U made of three 1-unit-wide bars on a 3x3 footprint.
            Vector2[] profile =
            {
                new(0, 0), new(3, 0), new(3, 3), new(2, 3), new(2, 1), new(1, 1), new(1, 3), new(0, 3),
            };

            var builder = new MeshBuilder();
            float zBottom = -height / 2f, zTop = height / 2f;
            var bottom = AddRing(builder, profile, zBottom);
            var top = AddRing(builder, profile, zTop);
            AddSideWalls(builder, bottom, top);

            // The cap is not star-shaped from any single boundary vertex (any diagonal crossing the
            // notch is outside the solid), so it is split by hand into 6 triangles using only the 8
            // boundary vertices - a Steiner point on an outer wall would create a T-junction against
            // that wall's single-span side-wall quad.
            AddUChannelCap(builder, top, reversed: false);
            AddUChannelCap(builder, bottom, reversed: true);

            return builder.Build();
        }

        public static TriangleMesh BoxWithNaNVertex()
        {
            var mesh = Box();
            var positions = mesh.Positions.ToArray();
            positions[0] = new Vector3(float.NaN, positions[0].Y, positions[0].Z);
            return new TriangleMesh(positions, mesh.Indices.ToArray());
        }

        public static TriangleMesh BoxWithDegenerateSlivers()
        {
            var mesh = Box();
            var positions = new List<Vector3>(mesh.Positions.ToArray());
            var indices = new List<int>(mesh.Indices.ToArray());

            // Three near-identical points: a triangle with essentially zero area appended on top of a valid box.
            // A needle, not just a small triangle: a long edge with almost no height is what the
            // scale-invariant degenerate test is looking for, not mere smallness.
            int a = positions.Count;
            positions.Add(new Vector3(0, 0, 1.5f));
            positions.Add(new Vector3(1, 0, 1.5f));
            positions.Add(new Vector3(0.5f, 1e-6f, 1.5f));
            indices.Add(a);
            indices.Add(a + 1);
            indices.Add(a + 2);

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }

        // --- shared construction helpers ---

        private static void AddBox(MeshBuilder builder, Vector3 halfExtents, Vector3 center)
        {
            int Corner(int sx, int sy, int sz) => builder.AddVertex(center + new Vector3(sx * halfExtents.X, sy * halfExtents.Y, sz * halfExtents.Z));

            int n000 = Corner(-1, -1, -1), n100 = Corner(1, -1, -1), n010 = Corner(-1, 1, -1), n110 = Corner(1, 1, -1);
            int n001 = Corner(-1, -1, 1), n101 = Corner(1, -1, 1), n011 = Corner(-1, 1, 1), n111 = Corner(1, 1, 1);

            // Each face listed CCW as seen from outside (u x v = outward normal for the chosen u, v).
            builder.AddQuad(n100, n110, n111, n101); // +X: u=+Y, v=+Z
            builder.AddQuad(n001, n011, n010, n000); // -X: u=+Z, v=+Y... traversed as (-Z,-Y)(+Z,-Y)(+Z,+Y)(-Z,+Y) at sx=-1
            builder.AddQuad(n010, n011, n111, n110); // +Y: u=+Z, v=+X
            builder.AddQuad(n000, n100, n101, n001); // -Y: u=+X, v=+Z... at sy=-1
            builder.AddQuad(n001, n101, n111, n011); // +Z: u=+X, v=+Y
            builder.AddQuad(n000, n010, n110, n100); // -Z: u=+Y, v=+X
        }

        private static void AddSphere(MeshBuilder builder, int latitudeSegments, int longitudeSegments, float radius, Vector3 center)
        {
            var rings = BuildLatitudeRings(builder, latitudeSegments, longitudeSegments, radius, center);

            int northPole = builder.AddVertex(center + new Vector3(0, 0, radius));
            int southPole = builder.AddVertex(center + new Vector3(0, 0, -radius));

            AddPoleCap(builder, northPole, rings[0], longitudeSegments, atNorthPole: true);
            for (int band = 0; band < rings.Count - 1; band++)
            {
                AddBand(builder, rings[band], rings[band + 1], longitudeSegments);
            }

            AddPoleCap(builder, southPole, rings[rings.Count - 1], longitudeSegments, atNorthPole: false);
        }

        /// <summary>The interior latitude rings of a UV sphere, from just below the north pole to just above the south pole. Each ring is ordered with increasing longitude (CCW viewed from +Z).</summary>
        private static List<int[]> BuildLatitudeRings(MeshBuilder builder, int latitudeSegments, int longitudeSegments, float radius, Vector3 center)
        {
            var rings = new List<int[]>();
            for (int lat = 1; lat < latitudeSegments; lat++)
            {
                double polarAngle = Math.PI * lat / latitudeSegments; // 0 at north pole, pi at south pole
                double ringRadius = radius * Math.Sin(polarAngle);
                double z = radius * Math.Cos(polarAngle);

                var ring = new int[longitudeSegments];
                for (int lon = 0; lon < longitudeSegments; lon++)
                {
                    double azimuth = 2 * Math.PI * lon / longitudeSegments;
                    var p = center + new Vector3(
                        (float)(ringRadius * Math.Cos(azimuth)),
                        (float)(ringRadius * Math.Sin(azimuth)),
                        (float)z);
                    ring[lon] = builder.AddVertex(p);
                }

                rings.Add(ring);
            }

            return rings;
        }

        private static void AddBand(MeshBuilder builder, int[] upperRing, int[] lowerRing, int longitudeSegments)
        {
            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                int lonNext = (lon + 1) % longitudeSegments;
                // "upper" plays the role of +Z (top), "lower" of -Z (bottom), in the validated (bottom,bottom+1,top+1,top) pattern.
                builder.AddQuad(lowerRing[lon], lowerRing[lonNext], upperRing[lonNext], upperRing[lon]);
            }
        }

        private static void AddPoleCap(MeshBuilder builder, int pole, int[] ring, int longitudeSegments, bool atNorthPole)
        {
            for (int lon = 0; lon < longitudeSegments; lon++)
            {
                int lonNext = (lon + 1) % longitudeSegments;
                if (atNorthPole)
                {
                    builder.AddTriangle(pole, ring[lon], ring[lonNext]);
                }
                else
                {
                    builder.AddTriangle(pole, ring[lonNext], ring[lon]);
                }
            }
        }

        /// <summary>Adds a closed ring of points at height z, CCW as seen from +Z looking down.</summary>
        private static int[] AddRing(MeshBuilder builder, Vector2[] profile, float z)
        {
            var ring = new int[profile.Length];
            for (int i = 0; i < profile.Length; i++)
            {
                ring[i] = builder.AddVertex(new Vector3(profile[i].X, profile[i].Y, z));
            }

            return ring;
        }

        private static void AddSideWalls(MeshBuilder builder, int[] bottomRing, int[] topRing)
        {
            int n = bottomRing.Length;
            for (int i = 0; i < n; i++)
            {
                int iNext = (i + 1) % n;
                builder.AddQuad(bottomRing[i], bottomRing[iNext], topRing[iNext], topRing[i]);
            }
        }

        private static void AddFan(MeshBuilder builder, int[] ring, int apex, bool reversed)
        {
            for (int i = 1; i < ring.Length - 1; i++)
            {
                if (!reversed)
                {
                    builder.AddTriangle(ring[apex], ring[i], ring[i + 1]);
                }
                else
                {
                    builder.AddTriangle(ring[apex], ring[i + 1], ring[i]);
                }
            }
        }

        /// <summary>
        /// Triangulates the U-channel cap (ring indices as laid out in <see cref="UChannel"/>) using
        /// only its own 8 boundary vertices: vertices 4 and 5 (the notch's inner corners) are the only
        /// reflex vertices, resolved by the diagonals 0-4 and 0-5, each triangle listed CCW as seen
        /// from above so the top cap (reversed: false) comes out +Z outward.
        /// </summary>
        private static void AddUChannelCap(MeshBuilder builder, int[] ring, bool reversed)
        {
            // ring: 0=(0,0) 1=(3,0) 2=(3,3) 3=(2,3) 4=(2,1) 5=(1,1) 6=(1,3) 7=(0,3)
            void Tri(int a, int b, int c)
            {
                if (!reversed)
                {
                    builder.AddTriangle(ring[a], ring[b], ring[c]);
                }
                else
                {
                    builder.AddTriangle(ring[a], ring[c], ring[b]);
                }
            }

            Tri(1, 2, 3);
            Tri(1, 3, 4);
            Tri(0, 1, 4);
            Tri(4, 5, 0);
            Tri(5, 6, 7);
            Tri(5, 7, 0);
        }

        /// <summary>
        /// Extrudes a solid between an outer and inner ring (both CCW as seen from +Z, matching index
        /// correspondence, e.g. index i is "the same direction" on both rings): outer wall facing out,
        /// inner wall facing into the hole, and annulus caps at top and bottom.
        /// </summary>
        private static void AddAnnulusExtrusion(MeshBuilder builder, Vector2[] outer, Vector2[] inner, float zBottom, float zTop)
        {
            int n = outer.Length;
            var outerBottom = new int[n];
            var outerTop = new int[n];
            var innerBottom = new int[n];
            var innerTop = new int[n];
            for (int i = 0; i < n; i++)
            {
                outerBottom[i] = builder.AddVertex(new Vector3(outer[i].X, outer[i].Y, zBottom));
                outerTop[i] = builder.AddVertex(new Vector3(outer[i].X, outer[i].Y, zTop));
                innerBottom[i] = builder.AddVertex(new Vector3(inner[i].X, inner[i].Y, zBottom));
                innerTop[i] = builder.AddVertex(new Vector3(inner[i].X, inner[i].Y, zTop));
            }

            for (int i = 0; i < n; i++)
            {
                int iNext = (i + 1) % n;

                // Outer wall faces outward.
                builder.AddQuad(outerBottom[i], outerBottom[iNext], outerTop[iNext], outerTop[i]);

                // Inner wall faces into the hole: same pattern with the two ring positions swapped.
                builder.AddQuad(innerBottom[iNext], innerBottom[i], innerTop[i], innerTop[iNext]);

                // Top annulus cap faces +Z: forward along the outer edge, backward along the inner edge.
                builder.AddQuad(outerTop[i], outerTop[iNext], innerTop[iNext], innerTop[i]);

                // Bottom annulus cap faces -Z: the mirror of the top cap.
                builder.AddQuad(outerBottom[iNext], outerBottom[i], innerBottom[i], innerBottom[iNext]);
            }
        }
    }
}
