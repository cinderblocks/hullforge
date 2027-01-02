using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using LibreMetaverse.ImportExport;

namespace HullForge.LibreMetaverse
{
    /// <summary>Builds physics shapes for a Second Life mesh prim, matching the viewer's Analyze and Simplify stages.</summary>
    public static class PhysicsShapes
    {
        /// <summary>
        /// All faces of <paramref name="prim"/> as one triangle mesh in the prim's own units: face-local vertex
        /// positions, unrotated and untranslated, scaled component-wise by <see cref="ModelPrim.Scale"/>. A
        /// non-positive scale component is treated as 1 rather than collapsing the mesh onto a plane - the same
        /// rule LibreMetaverse's own internal <c>ModelPhysics.BaseHull</c> applies when it builds the upload base
        /// hull, which this follows so the two agree on what "the mesh" means.
        /// </summary>
        public static TriangleMesh ToTriangleMesh(ModelPrim prim)
        {
            if (prim is null)
            {
                throw new ArgumentNullException(nameof(prim));
            }

            var scale = new Vector3(
                prim.Scale.X > 0f ? prim.Scale.X : 1f,
                prim.Scale.Y > 0f ? prim.Scale.Y : 1f,
                prim.Scale.Z > 0f ? prim.Scale.Z : 1f);

            var positions = new List<Vector3>();
            var indices = new List<int>();

            foreach (ModelFace face in prim.Faces)
            {
                int baseIndex = positions.Count;
                foreach (var vertex in face.Vertices)
                {
                    positions.Add(new Vector3(
                        vertex.Position.X * scale.X, vertex.Position.Y * scale.Y, vertex.Position.Z * scale.Z));
                }

                foreach (uint index in face.Indices)
                {
                    indices.Add(baseIndex + (int)index);
                }
            }

            return new TriangleMesh(positions.ToArray(), indices.ToArray());
        }

        /// <summary>
        /// The whole-model base hull: a quickhull of <paramref name="mesh"/> capped at
        /// <see cref="MeshPhysicsLimits.MaxVerticesPerHull"/> vertices, or the mesh's bounding box when the
        /// points are coincident, collinear, or coplanar, matching the viewer's own fallback.
        /// </summary>
        public static IReadOnlyList<Vector3> BuildBaseHull(TriangleMesh mesh)
        {
            if (mesh is null)
            {
                throw new ArgumentNullException(nameof(mesh));
            }

            try
            {
                ConvexHull hull = ConvexHull.Compute(mesh.Positions.Span, MeshPhysicsLimits.MaxVerticesPerHull);
                return hull.Vertices.ToArray();
            }
            catch (ArgumentException)
            {
                return BoxCorners(mesh.Bounds);
            }
        }

        /// <summary>Runs the open-source viewer's Analyze stage: a base hull plus a decomposition at <paramref name="options"/>'s settings.</summary>
        public static PhysicsDecomposition Analyze(
            TriangleMesh mesh,
            AnalyzeOptions options,
            IProgress<DecompositionProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (mesh is null)
            {
                throw new ArgumentNullException(nameof(mesh));
            }

            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            IReadOnlyList<Vector3> baseHull = BuildBaseHull(mesh);

            DecompositionOptions decompositionOptions = ToDecompositionOptions(options);
            decompositionOptions.Validate();

            DecompositionResult result = ConvexDecomposition.Default.Decompose(mesh, decompositionOptions, progress, cancellationToken);

            var hulls = new List<IReadOnlyList<Vector3>>(result.Hulls.Count);
            foreach (ConvexHull hull in result.Hulls)
            {
                hulls.Add(hull.Vertices.ToArray());
            }

            var decomposition = new PhysicsDecomposition(baseHull, hulls);
            decomposition.Validate();
            return decomposition;
        }

        /// <summary>
        /// Runs the open-source viewer's Simplify stage: merges <paramref name="input"/>'s hulls per
        /// <paramref name="options"/>, then re-caps every surviving hull to
        /// <see cref="MeshPhysicsLimits.MaxVerticesPerHull"/> (merging can grow a hull's vertex count past
        /// whatever cap produced it) and re-validates the grid's limits. The base hull is untouched: Simplify
        /// is a decomposed-hulls-only operation in the viewer, too.
        /// </summary>
        public static PhysicsDecomposition Simplify(PhysicsDecomposition input, SimplifyOptions options, CancellationToken cancellationToken = default)
        {
            if (input is null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var hulls = new List<ConvexHull>(input.Hulls.Count);
            foreach (IReadOnlyList<Vector3> points in input.Hulls)
            {
                hulls.Add(ConvexHull.Compute(ToArray(points)));
            }

            // DetailScale is passed straight through as HullTools.MergeByConcavity's own maxConcavity: both
            // SimplifyOptions.DetailScale's doc comment and HullTools.Concavity's actual implementation (M6)
            // already normalize by the same reference volume, so multiplying by it again (as DESIGN.md
            // section 4.3's pseudocode literally reads) would double-apply the normalization and pass a
            // threshold in the wrong units.
            IReadOnlyList<ConvexHull> merged = options.Method switch
            {
                SimplifyMethod.RetainPercent => HullTools.MergeToCount(
                    hulls, Math.Max(1, (int)Math.Round(options.RetainPercent * hulls.Count)), cancellationToken),
                SimplifyMethod.DetailScale => HullTools.MergeByConcavity(hulls, options.DetailScale, cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(options), options.Method, "Unknown simplify method."),
            };

            var resultHulls = new List<IReadOnlyList<Vector3>>(merged.Count);
            foreach (ConvexHull hull in merged)
            {
                ConvexHull capped = hull.Vertices.Length > MeshPhysicsLimits.MaxVerticesPerHull
                    ? HullTools.Reduce(hull, MeshPhysicsLimits.MaxVerticesPerHull)
                    : hull;
                resultHulls.Add(capped.Vertices.ToArray());
            }

            var decomposition = new PhysicsDecomposition(input.BaseHull, resultHulls);
            decomposition.Validate();
            return decomposition;
        }

        /// <summary><see cref="Analyze"/>, run on the thread pool so the calling thread is not blocked.</summary>
        public static Task<PhysicsDecomposition> AnalyzeAsync(
            TriangleMesh mesh,
            AnalyzeOptions options,
            IProgress<DecompositionProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => Task.Run(() => Analyze(mesh, options, progress, cancellationToken), cancellationToken);

        // The open-source viewer's six Voxel Resolution presets (DESIGN.md section 1.2); every other
        // AnalyzeOptions field maps directly onto its DecompositionOptions namesake, so only this needs a lookup.
        private static DecompositionOptions ToDecompositionOptions(AnalyzeOptions options) => new()
        {
            FillMode = options.FillMode,
            Resolution = ToVoxelCount(options.Resolution),
            MaxHulls = options.MaxHulls,
            MaxVerticesPerHull = options.MaxVerticesPerHull,
            MinVolumeErrorPercent = options.ErrorTolerancePercent,
        };

        private static int ToVoxelCount(VoxelResolution resolution) => resolution switch
        {
            VoxelResolution.Low => 200_000,
            VoxelResolution.Normal => 400_000,
            VoxelResolution.High => 800_000,
            VoxelResolution.VeryHigh => 1_200_000,
            VoxelResolution.Ultra => 1_600_000,
            VoxelResolution.Maximum => 2_000_000,
            _ => throw new ArgumentOutOfRangeException(nameof(resolution), resolution, null),
        };

        private static Vector3[] BoxCorners(BoundingBox bounds)
        {
            Vector3 min = bounds.Min, max = bounds.Max;
            return new[]
            {
                new Vector3(min.X, min.Y, min.Z), new Vector3(max.X, min.Y, min.Z),
                new Vector3(max.X, max.Y, min.Z), new Vector3(min.X, max.Y, min.Z),
                new Vector3(min.X, min.Y, max.Z), new Vector3(max.X, min.Y, max.Z),
                new Vector3(max.X, max.Y, max.Z), new Vector3(min.X, max.Y, max.Z),
            };
        }

        private static Vector3[] ToArray(IReadOnlyList<Vector3> points)
        {
            var array = new Vector3[points.Count];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = points[i];
            }

            return array;
        }
    }
}
