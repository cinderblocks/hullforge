using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using HullForge.Geometry;

namespace HullForge.Vhacd
{
    // Ported from V-HACD 4.1 (https://github.com/kmammou/v-hacd), Copyright (c) 2011 Khaled Mamou,
    // BSD-3-Clause (see THIRD-PARTY-NOTICES.md). VHACDImpl::Compute/CopyInputMesh/PerformConvexDecomposition
    // (lines 7112-7715): center and scale the input to a unit cube, weld near-duplicate vertices,
    // voxelize, recursively split the initial voxel hull (VoxelHull.cs) until every patch is done,
    // merge down to DecompositionOptions.MaxHulls (Merge.cs, M6), then shrink-wrap and rescale each
    // output hull back into the caller's own coordinates.
    //
    // Deviations from the upstream layout, none of which change which hulls a given input and options
    // produce:
    //  - The merge phase itself (cost matrix, priority queue, greedy merge) is `Merge.cs`, not inline
    //    here - same split upstream has between `PerformConvexDecomposition`'s merge block and its own
    //    static helpers, just as separate files instead of separate methods on one class.
    //  - `m_overallHullVolume` (the reference volume `Merge.Concavity` divides by) is read directly off
    //    `root.Hull` right after the initial unsplit voxel hull is built, before any plane split runs -
    //    identical to upstream's own timing (`VHACDImpl::PerformConvexDecomposition`, right after
    //    constructing its first `VoxelHull`).
    //  - `MaxConvexHullFragments` (upstream: 100,000, a safety valve against runaway recursion) is
    //    ported as a plain constant, not reachable through any public option.
    //  - Parallelism (M7) runs through `WorkScheduler`, not upstream's own `m_threadPool`/`ThreadPool`
    //    (a std::thread pool, replaced outright by .NET `Task` per DESIGN.md section 1.4) - see
    //    `WorkScheduler.cs`'s own header for what that replacement actually guarantees.
    /// <summary>A managed port of V-HACD 4.1. See <see cref="IConvexDecomposer"/> for the contract this implements.</summary>
    public sealed class VhacdDecomposer : IConvexDecomposer
    {
        private const int MaxConvexHullFragments = 100_000;

        /// <inheritdoc/>
        public string Name => "V-HACD";

        /// <inheritdoc/>
        public DecompositionResult Decompose(
            TriangleMesh mesh,
            DecompositionOptions? options = null,
            IProgress<DecompositionProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (mesh is null)
            {
                throw new ArgumentNullException(nameof(mesh));
            }

            var effectiveOptions = options ?? DecompositionOptions.Default;
            effectiveOptions.Validate();

            var elapsedByStage = new Dictionary<DecompositionStage, TimeSpan>();
            var stageTimer = Stopwatch.StartNew();
            void FinishStage(DecompositionStage stage)
            {
                elapsedByStage[stage] = stageTimer.Elapsed;
                stageTimer.Restart();
            }

            TriangleMesh repaired = MeshValidator.Repair(mesh, effectiveOptions.Repair, out IReadOnlyList<MeshDiagnostic> diagnostics);
            cancellationToken.ThrowIfCancellationRequested();

            // Center and scale to a unit-ish cube: every geometric stage from here through the end of
            // the recursive split works in this normalized space, exactly like upstream's own
            // `m_vertices`; only the final output hulls are transformed back (ScaleBackToOutputSpace).
            ReadOnlySpan<Vector3> originalPositions = repaired.Positions.Span;
            var boundsPoints = new Vec3d[originalPositions.Length];
            for (int i = 0; i < originalPositions.Length; i++)
            {
                boundsPoints[i] = Vec3d.FromSingle(originalPositions[i]);
            }

            Bounds3d bounds = Bounds3d.FromPoints(boundsPoints);
            Vec3d center = bounds.GetCenter();
            double scale = bounds.GetSize().MaxCoeff(out _);
            double recipScale = scale > 0.0 ? 1.0 / scale : 0.0;

            (Vec3d[] weldedVertices, int[] weldedIndices) = WeldVertices(originalPositions, repaired.Indices.Span, center, recipScale);
            progress?.Report(new DecompositionProgress(DecompositionStage.Voxelizing, 0, 0, "Building raycast mesh"));
            var sourceMeshTree = new AabbTree(weldedVertices, weldedIndices);
            cancellationToken.ThrowIfCancellationRequested();

            var volume = new Volume();
            volume.Voxelize(weldedVertices, weldedIndices, effectiveOptions.Resolution, effectiveOptions.FillMode, sourceMeshTree);
            progress?.Report(new DecompositionProgress(DecompositionStage.Voxelizing, 100, 5, "Voxelization complete"));
            FinishStage(DecompositionStage.Voxelizing);
            cancellationToken.ThrowIfCancellationRequested();

            var root = new VoxelHull(volume, effectiveOptions);
            double overallHullVolume = root.Hull?.Volume ?? 0.0;
            progress?.Report(new DecompositionProgress(DecompositionStage.BuildingInitialHull, 100, 10, "Initial convex hull complete"));
            FinishStage(DecompositionStage.BuildingInitialHull);
            cancellationToken.ThrowIfCancellationRequested();

            List<VoxelHull> finishedHulls = SplitRecursively(root, effectiveOptions, progress, cancellationToken);
            FinishStage(DecompositionStage.SplittingHulls);

            var leaves = new List<ConvexHullCore.Result>(finishedHulls.Count);
            foreach (VoxelHull leaf in finishedHulls)
            {
                if (leaf.Hull is ConvexHullCore.Result hull)
                {
                    leaves.Add(hull);
                }
            }

            int hullCountBeforeMerge = leaves.Count;

            IReadOnlyList<ConvexHullCore.Result> mergedHulls;
            if (leaves.Count > effectiveOptions.MaxHulls)
            {
                progress?.Report(new DecompositionProgress(DecompositionStage.MergingHulls, 0, 60, "Computing hull merge cost matrix"));
                mergedHulls = Merge.ReduceToMaxCount(
                    leaves, effectiveOptions.MaxHulls, overallHullVolume, effectiveOptions.MaxDegreeOfParallelism, progress, cancellationToken);
            }
            else
            {
                mergedHulls = leaves;
            }

            progress?.Report(new DecompositionProgress(DecompositionStage.MergingHulls, 100, 80, "Finished merging hulls"));
            FinishStage(DecompositionStage.MergingHulls);

            var outputHulls = new List<ConvexHull>(mergedHulls.Count);
            for (int i = 0; i < mergedHulls.Count; i++)
            {
                ConvexHullCore.Result hull = mergedHulls[i];
                if (hull.Vertices.Length > effectiveOptions.MaxVerticesPerHull || effectiveOptions.ShrinkWrap)
                {
                    hull = ShrinkWrap.Apply(hull, sourceMeshTree, effectiveOptions.MaxVerticesPerHull, volume.Scale, effectiveOptions.ShrinkWrap);
                }

                outputHulls.Add(ScaleBackToOutputSpace(hull, scale, center));

                if ((i & 0xFF) == 0)
                {
                    progress?.Report(new DecompositionProgress(
                        DecompositionStage.FinalizingResults, (i + 1) * 100.0 / mergedHulls.Count, 90, "Finalizing results"));
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }

            progress?.Report(new DecompositionProgress(DecompositionStage.FinalizingResults, 100, 100, "Finalized results"));
            FinishStage(DecompositionStage.FinalizingResults);

            (double meshVolume, _) = ConvexHullCore.Measure(boundsPoints, repaired.Indices.Span);
            double hullVolumeTotal = 0;
            foreach (ConvexHull hull in outputHulls)
            {
                hullVolumeTotal += hull.Volume;
            }

            // meshVolume is signed (negative for an input mesh with inconsistent or globally inverted
            // winding); hullVolumeTotal is always positive (hull.Volume is an unsigned magnitude). Taking
            // the mesh volume's magnitude before comparing - not just abs'ing the difference - is what
            // makes winding not affect the result: abs'ing only the final subtraction (as an earlier
            // version of this line did) compares a positive hull volume against a negative mesh volume
            // and still reports a large spurious error. MeshValidator does not check or repair winding
            // consistency (DESIGN.md section 6's table has no such row), so this is reachable from real
            // input, not just a theoretical case - caught testing the CLI (M10) against a hand-built OBJ
            // fixture with inverted winding.
            double meshVolumeMagnitude = Math.Abs(meshVolume);
            double volumeErrorPercent = meshVolumeMagnitude != 0
                ? Math.Abs(hullVolumeTotal - meshVolumeMagnitude) / meshVolumeMagnitude * 100.0
                : 0.0;

            var statistics = new DecompositionStatistics(
                repaired.TriangleCount,
                volume.DimX,
                volume.DimY,
                volume.DimZ,
                hullCountBeforeMerge,
                volumeErrorPercent,
                elapsedByStage);

            return new DecompositionResult(outputHulls, statistics, diagnostics);
        }

        // Upstream's own VertexIndex + GetIndex helper: welds near-duplicate vertices (granularity
        // 0.001, no grid snapping) after normalizing into centered/unit-scaled space, and drops any
        // triangle that degenerates to fewer than 3 distinct welded vertices.
        private static (Vec3d[] Vertices, int[] Indices) WeldVertices(
            ReadOnlySpan<Vector3> positions, ReadOnlySpan<int> indices, Vec3d center, double recipScale)
        {
            var weldedIndices = new List<int>(indices.Length);
            var index = new VertexIndex(granularity: 0.001, snapToGrid: false);

            for (int t = 0; t < indices.Length; t += 3)
            {
                int i1 = Weld(index, positions[indices[t]], center, recipScale);
                int i2 = Weld(index, positions[indices[t + 1]], center, recipScale);
                int i3 = Weld(index, positions[indices[t + 2]], center, recipScale);

                if (i1 == i2 || i1 == i3 || i2 == i3)
                {
                    continue;
                }

                weldedIndices.Add(i1);
                weldedIndices.Add(i2);
                weldedIndices.Add(i3);
            }

            var vertices = new Vec3d[index.VertexCount];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = index.Vertices[i];
            }

            return (vertices, weldedIndices.ToArray());
        }

        private static int Weld(VertexIndex index, Vector3 position, Vec3d center, double recipScale)
        {
            Vec3d normalized = (Vec3d.FromSingle(position) - center) * recipScale;
            return index.GetIndex(normalized, out _);
        }

        private static List<VoxelHull> SplitRecursively(
            VoxelHull root, DecompositionOptions options, IProgress<DecompositionProgress>? progress, CancellationToken cancellationToken)
        {
            var finished = new List<VoxelHull>();
            var pending = new List<VoxelHull> { root };
            double maxHulls = Math.Pow(2, options.MaxRecursionDepth);

            while (pending.Count > 0)
            {
                List<VoxelHull> current = pending;
                pending = new List<VoxelHull>();

                // Sequential: which hulls are already finished (and the safety valve that forces a
                // hull finished early once too many have accumulated) must see `finished.Count` grow in
                // the same order it always has, cap-hit or not, regardless of how many threads perform
                // the actual splits below (DESIGN.md section 5 rule 2).
                var active = new List<VoxelHull>(current.Count);
                foreach (VoxelHull hull in current)
                {
                    int count = current.Count + finished.Count;
                    if (hull.IsComplete() || count > MaxConvexHullFragments)
                    {
                        if (hull.Hull is not null)
                        {
                            finished.Add(hull);
                        }
                    }
                    else
                    {
                        active.Add(hull);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                // Each hull's plane split reads and mutates only its own private state (and that of the
                // two new children it builds); nothing here reads another hull's state, so every hull in
                // `active` can split concurrently without changing which children it produces.
                WorkScheduler.ForEach(active.Count, i => active[i].PerformPlaneSplit(), options.MaxDegreeOfParallelism, cancellationToken);

                foreach (VoxelHull hull in active)
                {
                    if (hull.ChildA is not null) pending.Add(hull.ChildA);
                    if (hull.ChildB is not null) pending.Add(hull.ChildB);
                }

                double stageProgress = Math.Min(100.0, (finished.Count + pending.Count) * 100.0 / maxHulls);
                progress?.Report(new DecompositionProgress(DecompositionStage.SplittingHulls, stageProgress, 50, "Splitting voxel hulls"));
            }

            return finished;
        }

        private static ConvexHull ScaleBackToOutputSpace(ConvexHullCore.Result hull, double scale, Vec3d center)
        {
            var rescaled = new Vec3d[hull.Vertices.Length];
            for (int i = 0; i < rescaled.Length; i++)
            {
                rescaled[i] = hull.Vertices[i] * scale + center;
            }

            (double volume, Vec3d centroid) = ConvexHullCore.Measure(rescaled, hull.Indices);

            var vertices = new Vector3[rescaled.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = rescaled[i].ToSingle();
            }

            return new ConvexHull(vertices, hull.Indices, volume, centroid.ToSingle());
        }
    }
}
