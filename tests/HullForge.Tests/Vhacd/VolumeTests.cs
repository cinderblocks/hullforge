using System;
using System.Collections.Generic;
using System.Numerics;
using HullForge.Geometry;
using HullForge.Tests.Fixtures;
using HullForge.Vhacd;
using NUnit.Framework;

namespace HullForge.Tests.Vhacd
{
    /// <summary>
    /// Native V-HACD goldens are not available yet (DESIGN.md's M5/M6 reference-comparison
    /// infrastructure; see STATUS.md), so these pin self-computed invariants instead: conservation of
    /// voxel counts, the behaviour each FillMode promises, and the pow-replacement's grid dimension for
    /// every Second Life resolution preset.
    /// </summary>
    [TestFixture]
    public class VolumeTests
    {
        private static Vec3d[] ToVec3d(ReadOnlySpan<Vector3> positions)
        {
            var result = new Vec3d[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                result[i] = Vec3d.FromSingle(positions[i]);
            }

            return result;
        }

        private static Volume Voxelize(TriangleMesh mesh, int resolution, FillMode fillMode, AabbTree? aabbTree = null)
        {
            var volume = new Volume();
            volume.Voxelize(ToVec3d(mesh.Positions.Span), mesh.Indices.Span, resolution, fillMode, aabbTree);
            return volume;
        }

        private static Dictionary<VoxelValue, int> Tally(Volume volume)
        {
            var counts = new Dictionary<VoxelValue, int>();
            for (int i = 0; i < volume.DimX; i++)
            {
                for (int j = 0; j < volume.DimY; j++)
                {
                    for (int k = 0; k < volume.DimZ; k++)
                    {
                        VoxelValue v = volume.GetVoxel(i, j, k);
                        counts[v] = CountOf(counts, v) + 1;
                    }
                }
            }

            return counts;
        }

        private static int CountOf(Dictionary<VoxelValue, int> counts, VoxelValue value) =>
            counts.TryGetValue(value, out int c) ? c : 0;

        [TestCase(200_000, 84)]
        [TestCase(400_000, 105)]
        [TestCase(800_000, 133)]
        [TestCase(1_200_000, 152)]
        [TestCase(1_600_000, 167)]
        [TestCase(2_000_000, 180)]
        public void GridDimension_matches_the_pow_replacement_for_every_Second_Life_preset(int resolution, int expectedDimX)
        {
            // A cube so the dominant-axis grid count (DimX, per the tie-break in Volume.Voxelize) is
            // exactly `dim` with no aspect-ratio scaling muddying the pinned value.
            TriangleMesh cube = MeshFixtures.Box(new Vector3(1, 1, 1));
            Volume volume = Voxelize(cube, resolution, FillMode.SurfaceOnly);

            Assert.That(volume.DimX, Is.EqualTo(expectedDimX));
        }

        [TestCase(FillMode.FloodFill)]
        [TestCase(FillMode.SurfaceOnly)]
        public void Every_voxel_in_the_grid_ends_up_classified(FillMode fillMode)
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            Volume volume = Voxelize(box, 50_000, fillMode);

            var counts = Tally(volume);
            int total = volume.DimX * volume.DimY * volume.DimZ;

            Assert.That(CountOf(counts, VoxelValue.Undefined), Is.Zero, "every voxel must end up classified");
            Assert.That(
                CountOf(counts, VoxelValue.OnSurface) + CountOf(counts, VoxelValue.Inside) + CountOf(counts, VoxelValue.Outside),
                Is.EqualTo(total));
        }

        [Test]
        public void SurfaceOnly_marks_no_voxel_as_interior()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            Volume volume = Voxelize(box, 50_000, FillMode.SurfaceOnly);

            Assert.That(volume.InteriorVoxelCount, Is.Zero);
        }

        [Test]
        public void FloodFill_gives_a_closed_box_a_nonempty_interior()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            Volume volume = Voxelize(box, 50_000, FillMode.FloodFill);

            Assert.That(volume.InteriorVoxelCount, Is.GreaterThan(0));
            Assert.That(volume.InteriorVoxelCount, Is.EqualTo(CountOf(Tally(volume), VoxelValue.Inside)));
            Assert.That(volume.SurfaceVoxelCount, Is.EqualTo(CountOf(Tally(volume), VoxelValue.OnSurface)));
        }

        [Test]
        public void Box_interior_count_is_close_to_the_hollowed_out_grid()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            Volume volume = Voxelize(box, 50_000, FillMode.FloodFill);

            double expected = (double)(volume.DimX - 2) * (volume.DimY - 2) * (volume.DimZ - 2);
            Assert.That((double)volume.InteriorVoxelCount, Is.EqualTo(expected).Within(expected * 0.15 + 10.0));
        }

        [Test]
        public void Raycast_and_FloodFill_agree_closely_on_a_closed_box()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));

            Volume flood = Voxelize(box, 50_000, FillMode.FloodFill);

            var aabbTree = new AabbTree(ToVec3d(box.Positions.Span), box.Indices.Span);
            Volume raycast = Voxelize(box, 50_000, FillMode.Raycast, aabbTree);

            double tolerance = flood.InteriorVoxelCount * 0.05 + 5.0;
            Assert.That((double)raycast.InteriorVoxelCount, Is.EqualTo((double)flood.InteriorVoxelCount).Within(tolerance));
        }

        [Test]
        public void OpenHemisphere_leaks_under_FloodFill_but_not_under_Raycast()
        {
            TriangleMesh hemisphere = MeshFixtures.OpenHemisphere();

            Volume flood = Voxelize(hemisphere, 50_000, FillMode.FloodFill);

            var aabbTree = new AabbTree(ToVec3d(hemisphere.Positions.Span), hemisphere.Indices.Span);
            Volume raycast = Voxelize(hemisphere, 50_000, FillMode.Raycast, aabbTree);

            Assert.That(flood.InteriorVoxelCount, Is.Zero,
                "the hole lets the outside flood fill reach every non-surface voxel");
            Assert.That(raycast.InteriorVoxelCount, Is.GreaterThan(0),
                "raycast classifies by a 6-ray majority vote, which tolerates the hole");
        }

        [Test]
        public void Higher_resolution_does_not_decrease_surface_voxel_count()
        {
            TriangleMesh sphere = MeshFixtures.Sphere();

            Volume low = Voxelize(sphere, 5_000, FillMode.SurfaceOnly);
            Volume high = Voxelize(sphere, 200_000, FillMode.SurfaceOnly);

            Assert.That(high.SurfaceVoxelCount, Is.GreaterThan(low.SurfaceVoxelCount));
        }

        [Test]
        public void Raycast_without_an_AabbTree_throws()
        {
            TriangleMesh box = MeshFixtures.Box(new Vector3(1, 1, 1));
            var volume = new Volume();

            Assert.Throws<ArgumentNullException>(() =>
                volume.Voxelize(ToVec3d(box.Positions.Span), box.Indices.Span, 50_000, FillMode.Raycast, null));
        }

        [Test]
        public void An_empty_point_set_leaves_the_volume_unvoxelized()
        {
            var volume = new Volume();
            volume.Voxelize(ReadOnlySpan<Vec3d>.Empty, ReadOnlySpan<int>.Empty, 50_000, FillMode.SurfaceOnly, null);

            Assert.That(volume.SurfaceVoxelCount, Is.Zero);
            Assert.That(volume.InteriorVoxelCount, Is.Zero);
        }
    }
}
