using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using LibreMetaverse.ImportExport;
using LmvQuaternion = LibreMetaverse.Quaternion;
using LmvVector3 = LibreMetaverse.Vector3;

namespace HullForge.Cli
{
    /// <summary>Loads an OBJ or glTF/GLB file and combines every prim it contains into one <see cref="TriangleMesh"/>.</summary>
    internal static class ModelMeshLoader
    {
        public static TriangleMesh Load(string path, out IReadOnlyList<ModelDiagnostic> diagnostics)
        {
            IDiagnosticModelLoader loader = CreateLoader(path);
            ModelLoadResult result = loader.LoadWithDiagnostics(path, loadImages: false);
            diagnostics = result.Diagnostics;

            if (result.HasErrors || result.Prims.Count == 0)
            {
                return new TriangleMesh(Array.Empty<Vector3>(), Array.Empty<int>());
            }

            var positions = new List<Vector3>();
            var indices = new List<int>();

            foreach (ModelPrim prim in result.Prims)
            {
                AppendPrim(prim, positions, indices);
            }

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }

        private static IDiagnosticModelLoader CreateLoader(string path)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            return extension switch
            {
                ".obj" => new ObjLoader(),
                ".gltf" or ".glb" => new GltfLoader(),
                _ => throw new NotSupportedException(
                    $"'{extension}' is not a supported input format; use .obj, .gltf, or .glb."),
            };
        }

        /// <summary>
        /// Appends one prim's faces to the combined mesh, transformed by its own Position/Rotation/Scale -
        /// required for glTF, whose loader fits each mesh to the unit cube and records the node transform
        /// that undoes this (see <c>GltfLoader.Parse</c>); a no-op in effect for OBJ, whose loader leaves
        /// Position at the origin, Rotation at identity, and Scale at its unset zero default, which the
        /// same non-positive-clamped-to-1 rule <c>ModelPhysics.BaseHull</c> uses turns into an identity
        /// scale too - so both loaders go through the one combining rule correctly.
        /// </summary>
        private static void AppendPrim(ModelPrim prim, List<Vector3> positions, List<int> indices)
        {
            LmvVector3 lmvScale = prim.Scale;
            var scale = new Vector3(
                lmvScale.X > 0f ? lmvScale.X : 1f,
                lmvScale.Y > 0f ? lmvScale.Y : 1f,
                lmvScale.Z > 0f ? lmvScale.Z : 1f);

            LmvQuaternion lmvRotation = prim.Rotation;
            var rotation = new Quaternion(lmvRotation.X, lmvRotation.Y, lmvRotation.Z, lmvRotation.W);

            LmvVector3 lmvPosition = prim.Position;
            var position = new Vector3(lmvPosition.X, lmvPosition.Y, lmvPosition.Z);

            foreach (ModelFace face in prim.Faces)
            {
                int baseIndex = positions.Count;
                foreach (var vertex in face.Vertices)
                {
                    var local = new Vector3(vertex.Position.X * scale.X, vertex.Position.Y * scale.Y, vertex.Position.Z * scale.Z);
                    positions.Add(Vector3.Transform(local, rotation) + position);
                }

                foreach (uint index in face.Indices)
                {
                    indices.Add(baseIndex + (int)index);
                }
            }
        }
    }
}
