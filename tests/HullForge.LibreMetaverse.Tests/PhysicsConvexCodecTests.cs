using System.Collections.Generic;
using System.Numerics;
using HullForge.LibreMetaverse.Tests.Fixtures;
using LibreMetaverse.Assets;
using LibreMetaverse.ImportExport;
using LibreMetaverse.Rendering;
using LibreMetaverse.StructuredData;
using NUnit.Framework;
using LmvHelpers = LibreMetaverse.Helpers;
using LmvPrimitive = LibreMetaverse.Primitive;
using LmvUUID = LibreMetaverse.UUID;
using LmvVector3 = LibreMetaverse.Vector3;

namespace HullForge.LibreMetaverse.Tests
{
    [TestFixture]
    public class PhysicsConvexCodecTests
    {
        private static List<Vector3> CubeHull(float half = 1f) => new()
        {
            new(-half, -half, -half), new(half, -half, -half), new(half, half, -half), new(-half, half, -half),
            new(-half, -half, half), new(half, -half, half), new(half, half, half), new(-half, half, half),
        };

        [Test]
        public void Encode_then_Decode_round_trips_within_one_quantum()
        {
            List<Vector3> baseHull = CubeHull();
            var hulls = new List<IReadOnlyList<Vector3>> { CubeHull(0.25f) };
            var decomposition = new PhysicsDecomposition(baseHull, hulls);

            OSDMap block = PhysicsConvexCodec.Encode(decomposition);
            PhysicsDecomposition decoded = PhysicsConvexCodec.Decode(block);

            Assert.That(decoded.BaseHull.Count, Is.EqualTo(baseHull.Count));
            Assert.That(decoded.Hulls.Count, Is.EqualTo(1));
            Assert.That(decoded.Hulls[0].Count, Is.EqualTo(hulls[0].Count));

            const float quantum = 2f / 65535f; // the encoded domain spans [-1, 1] on every axis
            for (int i = 0; i < baseHull.Count; i++)
            {
                Assert.That(Vector3.Distance(decoded.BaseHull[i], baseHull[i]), Is.LessThanOrEqualTo(quantum * 2));
            }
        }

        [Test]
        public void Encode_of_a_256_point_hull_writes_HullList_byte_0_and_round_trips()
        {
            var points = new List<Vector3>(256);
            for (int i = 0; i < 256; i++)
            {
                points.Add(new Vector3(i * 0.01f, (i % 16) * 0.1f, (i % 4) * 0.25f));
            }

            var decomposition = new PhysicsDecomposition(CubeHull(), new List<IReadOnlyList<Vector3>> { points });

            OSDMap block = PhysicsConvexCodec.Encode(decomposition);
            byte[] hullList = block["HullList"];
            Assert.That(hullList.Length, Is.EqualTo(1));
            Assert.That(hullList[0], Is.EqualTo(0), "256 points must wrap to the byte 0, not 256 (which does not fit in a byte).");

            PhysicsDecomposition decoded = PhysicsConvexCodec.Decode(block);
            Assert.That(decoded.Hulls.Count, Is.EqualTo(1));
            Assert.That(decoded.Hulls[0].Count, Is.EqualTo(256));
        }

        [Test]
        public void Encode_expands_a_degenerate_axis_so_a_flat_hull_round_trips()
        {
            var flatHull = new List<Vector3> { new(-1, -1, 0), new(1, -1, 0), new(1, 1, 0), new(-1, 1, 0) };
            var decomposition = new PhysicsDecomposition(flatHull, new List<IReadOnlyList<Vector3>>());

            OSDMap block = PhysicsConvexCodec.Encode(decomposition);
            PhysicsDecomposition decoded = PhysicsConvexCodec.Decode(block);

            Assert.That(decoded.BaseHull.Count, Is.EqualTo(4));
            foreach (Vector3 p in decoded.BaseHull)
            {
                Assert.That(p.Z, Is.EqualTo(0f).Within(1e-3f));
            }
        }

        [Test]
        public void Decode_falls_back_to_the_documented_domain_when_Min_and_Max_are_absent()
        {
            var block = new OSDMap
            {
                ["BoundingVerts"] = new byte[]
                {
                    0, 0, 0, 0, 0, 0,
                    255, 255, 255, 255, 255, 255,
                    0, 0, 255, 255, 0, 0,
                    255, 255, 0, 0, 255, 255,
                },
            };

            PhysicsDecomposition decoded = PhysicsConvexCodec.Decode(block);

            Assert.That(decoded.BaseHull[0], Is.EqualTo(new Vector3(-0.5f, -0.5f, -0.5f)));
            Assert.That(decoded.BaseHull[1], Is.EqualTo(new Vector3(0.5f, 0.5f, 0.5f)));
        }

        [Test]
        public void Our_own_decode_agrees_with_LibreMetaverses_own_decoder_in_quantized_space()
        {
            List<Vector3> baseHull = CubeHull();
            var hulls = new List<IReadOnlyList<Vector3>> { CubeHull(0.25f), CubeHull(0.5f) };
            var decomposition = new PhysicsDecomposition(baseHull, hulls);

            OSDMap block = PhysicsConvexCodec.Encode(decomposition);
            byte[] compressed = LmvHelpers.ZCompressOSD(block);

            var foundry = new MeshFoundry();
            List<List<LmvVector3>> theirHulls = foundry.MeshSubMeshAsConvexHulls(
                new LmvPrimitive(), compressed, out List<LmvVector3> theirBaseHull);

            PhysicsDecomposition ours = PhysicsConvexCodec.Decode(block);

            Assert.That(theirBaseHull.Count, Is.EqualTo(ours.BaseHull.Count));
            const float tolerance = 4f * 2f / 65535f; // a couple of quanta, to absorb MeshFoundry's zero-snap (DESIGN.md section 1.1)
            for (int i = 0; i < theirBaseHull.Count; i++)
            {
                var theirs = new Vector3(theirBaseHull[i].X, theirBaseHull[i].Y, theirBaseHull[i].Z);
                Assert.That(Vector3.Distance(theirs, ours.BaseHull[i]), Is.LessThanOrEqualTo(tolerance));
            }

            Assert.That(theirHulls.Count, Is.EqualTo(ours.Hulls.Count));
            for (int h = 0; h < theirHulls.Count; h++)
            {
                Assert.That(theirHulls[h].Count, Is.EqualTo(ours.Hulls[h].Count));
                for (int i = 0; i < theirHulls[h].Count; i++)
                {
                    var theirs = new Vector3(theirHulls[h][i].X, theirHulls[h][i].Y, theirHulls[h][i].Z);
                    Assert.That(Vector3.Distance(theirs, ours.Hulls[h][i]), Is.LessThanOrEqualTo(tolerance));
                }
            }
        }

        [Test]
        public void ReplaceInAsset_round_trips_through_a_real_ModelPrim_asset_and_leaves_other_parts_intact()
        {
            TriangleMesh mesh = PrimMeshFixtures.Box();
            ModelPrim prim = PrimMeshFixtures.ToModelPrim(mesh);
            prim.CreateAsset(LmvUUID.Random());
            byte[] originalAsset = prim.Asset;

            var decomposition = new PhysicsDecomposition(CubeHull(), new List<IReadOnlyList<Vector3>> { CubeHull(0.5f) });
            OSDMap block = PhysicsConvexCodec.Encode(decomposition);

            byte[] patchedAsset = PhysicsConvexCodec.ReplaceInAsset(originalAsset, block);

            var original = new AssetMesh(LmvUUID.Random(), originalAsset);
            Assert.That(original.Decode(), Is.True);

            var patched = new AssetMesh(LmvUUID.Random(), patchedAsset);
            Assert.That(patched.Decode(), Is.True);

            // The other parts (high_lod, the creator/date header fields) survive untouched.
            Assert.That(patched.MeshData["high_lod"].ToString(), Is.EqualTo(original.MeshData["high_lod"].ToString()));
            Assert.That(patched.MeshData["creator"].AsUUID(), Is.EqualTo(original.MeshData["creator"].AsUUID()));

            // physics_convex is now ours, not the upload stub.
            var physicsConvex = (OSDMap)patched.MeshData["physics_convex"];
            PhysicsDecomposition decoded = PhysicsConvexCodec.Decode(physicsConvex);
            Assert.That(decoded.Hulls.Count, Is.EqualTo(1));
        }

        [Test]
        public void ReplaceInAsset_adds_a_physics_convex_part_when_the_asset_has_none()
        {
            // A header with only a single non-physics part, built the same way BuildAsset does - the part's
            // bytes have to be genuinely valid compressed LLSD, since AssetMesh.Decode() decompresses every
            // declared part (not just ones it recognizes by name) and fails the whole decode otherwise.
            byte[] highLodBytes = LmvHelpers.ZCompressOSD(new OSDMap());
            var header = new OSDMap
            {
                ["version"] = 1,
                ["high_lod"] = new OSDMap { ["offset"] = 0, ["size"] = highLodBytes.Length },
            };
            byte[] headerBytes = OSDParser.SerializeLLSDBinary(header, false);
            byte[] asset = new byte[headerBytes.Length + highLodBytes.Length];
            System.Buffer.BlockCopy(headerBytes, 0, asset, 0, headerBytes.Length);
            System.Buffer.BlockCopy(highLodBytes, 0, asset, headerBytes.Length, highLodBytes.Length);

            var decomposition = new PhysicsDecomposition(CubeHull(), new List<IReadOnlyList<Vector3>>());
            OSDMap block = PhysicsConvexCodec.Encode(decomposition);

            byte[] patched = PhysicsConvexCodec.ReplaceInAsset(asset, block);

            var decodedAsset = new AssetMesh(LmvUUID.Random(), patched);
            Assert.That(decodedAsset.Decode(), Is.True);
            Assert.That(decodedAsset.MeshData.ContainsKey("physics_convex"), Is.True);
        }
    }
}
