using System;
using System.Collections.Generic;
using System.Numerics;
using LibreMetaverse.ImportExport;
using LibreMetaverse.PrimMesher;
using LibreMetaverse.Rendering;
using LmvVector2 = LibreMetaverse.Vector2;
using LmvVector3 = LibreMetaverse.Vector3;

namespace HullForge.LibreMetaverse.Tests.Fixtures
{
    /// <summary>Second Life prim shapes built with LibreMetaverse.PrimMesher, per DESIGN.md section 7.2.</summary>
    internal static class PrimMeshFixtures
    {
        public static TriangleMesh Box()
        {
            var pm = new PrimMesh(4, 0f, 1f, 0f, 4);
            pm.Extrude(PathType.Linear);
            return ToTriangleMesh(pm);
        }

        public static TriangleMesh Cylinder()
        {
            var pm = new PrimMesh(24, 0f, 1f, 0f, 4);
            pm.Extrude(PathType.Linear);
            return ToTriangleMesh(pm);
        }

        public static TriangleMesh Torus()
        {
            var pm = new PrimMesh(24, 0f, 1f, 0f, 4) { holeSizeX = 1f, holeSizeY = 0.25f };
            pm.Extrude(PathType.Circular);
            return ToTriangleMesh(pm);
        }

        public static TriangleMesh Sphere()
        {
            var pm = new PrimMesh(24, 0f, 1f, 0f, 4) { sphereMode = true, holeSizeX = 1f, holeSizeY = 0.5f };
            pm.Extrude(PathType.Circular);
            return ToTriangleMesh(pm);
        }

        public static TriangleMesh Prism()
        {
            var pm = new PrimMesh(3, 0f, 1f, 0f, 3);
            pm.Extrude(PathType.Linear);
            return ToTriangleMesh(pm);
        }

        /// <summary>Wraps <paramref name="mesh"/> as a single-face <see cref="ModelPrim"/>, scaled by <paramref name="scale"/> (default 1,1,1).</summary>
        public static ModelPrim ToModelPrim(TriangleMesh mesh, Vector3? scale = null)
        {
            Vector3 s = scale ?? Vector3.One;
            ReadOnlySpan<Vector3> positions = mesh.Positions.Span;
            ReadOnlySpan<int> indices = mesh.Indices.Span;

            var face = new ModelFace();
            for (int i = 0; i < positions.Length; i++)
            {
                face.Vertices.Add(new Vertex
                {
                    Position = new LmvVector3(positions[i].X, positions[i].Y, positions[i].Z),
                    Normal = new LmvVector3(0f, 0f, 1f),
                    TexCoord = new LmvVector2(0f, 0f),
                });
            }

            foreach (int index in indices)
            {
                face.Indices.Add((uint)index);
            }

            return new ModelPrim
            {
                Scale = new LmvVector3(s.X, s.Y, s.Z),
                Faces = new List<ModelFace> { face },
            };
        }

        private static TriangleMesh ToTriangleMesh(PrimMesh pm)
        {
            var positions = new Vector3[pm.coords.Count];
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = new Vector3(pm.coords[i].X, pm.coords[i].Y, pm.coords[i].Z);
            }

            var indices = new int[pm.faces.Count * 3];
            for (int i = 0; i < pm.faces.Count; i++)
            {
                indices[i * 3] = pm.faces[i].v1;
                indices[i * 3 + 1] = pm.faces[i].v2;
                indices[i * 3 + 2] = pm.faces[i].v3;
            }

            return new TriangleMesh(positions, indices);
        }
    }
}
