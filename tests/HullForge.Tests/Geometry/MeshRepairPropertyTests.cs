using System;
using System.Linq;
using System.Numerics;
using CsCheck;
using HullForge.Geometry;
using HullForge.Tests.Fixtures;
using NUnit.Framework;

namespace HullForge.Tests.Geometry
{
    /// <summary>
    /// Randomized corruptions of an otherwise-valid mesh must never produce anything other than a
    /// repaired, diagnostic-free-of-errors mesh or a <see cref="MeshValidationException"/> - and the
    /// outcome for a given input and options must not depend on which run it is.
    /// </summary>
    [TestFixture]
    public class MeshRepairPropertyTests
    {
        private enum Corruption
        {
            None,
            NonFiniteVertex,
            DegenerateTriangle,
            OutOfRangeIndex,
            DuplicateVertex,
        }

        private static readonly Gen<(Corruption Kind, int Seed)> Corruptions =
            Gen.Select(Gen.Int[0, 4], Gen.Int[0, 1_000_000])
                .Select(t => ((Corruption)t.Item1, t.Item2));

        [Test]
        public void Repair_never_produces_anything_but_a_clean_mesh_or_a_validation_exception()
        {
            Corruptions.Sample(c =>
            {
                var mesh = Corrupt(MeshFixtures.Box(), c.Kind, c.Seed);

                TriangleMesh? repaired = null;
                MeshValidationException? thrown = null;
                try
                {
                    repaired = MeshValidator.Repair(mesh, MeshRepairOptions.Default, out _);
                }
                catch (MeshValidationException ex)
                {
                    thrown = ex;
                }

                if (thrown != null)
                {
                    Assert.That(thrown.Diagnostics, Is.Not.Empty, $"[{c.Kind}] a thrown exception must say why.");
                    return;
                }

                var report = MeshValidator.Validate(repaired!);
                Assert.That(report.Diagnostics, Has.None.Matches<MeshDiagnostic>(d => d != null && d.Severity == MeshDiagnosticSeverity.Error),
                    $"[{c.Kind}] a mesh Repair returned without throwing must not still contain an error-level finding.");
            }, iter: 200);
        }

        [Test]
        public void Repair_is_deterministic_for_the_same_input_and_options()
        {
            Corruptions.Sample(c =>
            {
                var mesh = Corrupt(MeshFixtures.Box(), c.Kind, c.Seed);

                var first = TryRepair(mesh);
                var second = TryRepair(mesh);

                Assert.That(first.Threw, Is.EqualTo(second.Threw), $"[{c.Kind}]");
                if (first.Threw)
                {
                    Assert.That(first.ExceptionDiagnosticCodes, Is.EqualTo(second.ExceptionDiagnosticCodes), $"[{c.Kind}]");
                }
                else
                {
                    Assert.That(first.Positions, Is.EqualTo(second.Positions), $"[{c.Kind}]");
                    Assert.That(first.Indices, Is.EqualTo(second.Indices), $"[{c.Kind}]");
                    Assert.That(first.AppliedCount, Is.EqualTo(second.AppliedCount), $"[{c.Kind}]");
                }
            }, iter: 200);
        }

        private readonly record struct RepairOutcome(
            bool Threw, Vector3[]? Positions, int[]? Indices, int AppliedCount, string[]? ExceptionDiagnosticCodes);

        private static RepairOutcome TryRepair(TriangleMesh mesh)
        {
            try
            {
                var repaired = MeshValidator.Repair(mesh, MeshRepairOptions.Default, out var applied);
                return new RepairOutcome(false, repaired.Positions.ToArray(), repaired.Indices.ToArray(), applied.Count, null);
            }
            catch (MeshValidationException ex)
            {
                return new RepairOutcome(true, null, null, 0, ex.Diagnostics.Select(d => d.Code).ToArray());
            }
        }

        private static TriangleMesh Corrupt(TriangleMesh mesh, Corruption kind, int seed)
        {
            var rnd = new Random(seed);
            var positions = mesh.Positions.ToArray();
            var indices = mesh.Indices.ToArray();

            switch (kind)
            {
                case Corruption.None:
                    break;
                case Corruption.NonFiniteVertex:
                    positions[rnd.Next(positions.Length)] = new Vector3(float.NaN, 0, 0);
                    break;
                case Corruption.DegenerateTriangle:
                    {
                        // Collapse a random triangle's vertices onto one another: zero area, however sized.
                        int t = rnd.Next(indices.Length / 3) * 3;
                        positions[indices[t + 1]] = positions[indices[t]];
                        positions[indices[t + 2]] = positions[indices[t]];
                        break;
                    }
                case Corruption.OutOfRangeIndex:
                    indices[rnd.Next(indices.Length)] = positions.Length + rnd.Next(1, 100);
                    break;
                case Corruption.DuplicateVertex:
                    {
                        // An extra triangle re-using an existing vertex by value, at a new index.
                        var extended = new Vector3[positions.Length + 1];
                        Array.Copy(positions, extended, positions.Length);
                        extended[extended.Length - 1] = positions[0];
                        var extendedIndices = new int[indices.Length + 3];
                        Array.Copy(indices, extendedIndices, indices.Length);
                        extendedIndices[extendedIndices.Length - 3] = positions.Length;
                        extendedIndices[extendedIndices.Length - 2] = indices[0];
                        extendedIndices[extendedIndices.Length - 1] = indices[1];
                        return new TriangleMesh(extended, extendedIndices);
                    }
            }

            return new TriangleMesh(positions, indices);
        }
    }
}
