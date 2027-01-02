using System;
using System.IO;
using System.Text;
using CsCheck;
using NUnit.Framework;

namespace HullForge.Cli.Tests
{
    /// <summary>
    /// DESIGN.md section 10's M11 goal: a short fuzz loop over corrupt OBJ files in the CLI test.
    /// Calls <see cref="Program.Main"/> directly in-process (made <c>internal</c>, not
    /// <c>private</c>, for exactly this - see <c>Program.cs</c>'s own comment) rather than spawning
    /// the built executable per trial, since the trial count is in the hundreds.
    /// </summary>
    [TestFixture]
    public class CliFuzzTests
    {
        private static readonly byte[] ValidBoxObj = Encoding.UTF8.GetBytes(
            """
            v -1 -1 -1
            v 1 -1 -1
            v 1 1 -1
            v -1 1 -1
            v -1 -1 1
            v 1 -1 1
            v 1 1 1
            v -1 1 1
            f 3 2 1
            f 4 3 1
            f 8 3 4
            f 8 7 3
            f 6 2 3
            f 6 3 7
            f 6 5 2
            f 5 1 2
            f 5 7 8
            f 5 6 7
            f 5 8 1
            f 8 4 1
            """);

        // Random byte-level mutations (overwrite, not insert/delete, so a mutation can land on any
        // byte of a valid file including its structural characters: 'v'/'f', whitespace, digits,
        // newlines) on top of the known-good box fixture CI's own smoke test uses. This is
        // deliberately a mutation of real OBJ content, not pure random garbage - DESIGN.md asks for
        // "corrupt OBJ files", which a once-valid-now-damaged file represents better than bytes with
        // no relationship to the format at all (ModelMeshLoader's extension dispatch already commits
        // to the OBJ parser regardless, so a fully unstructured input would mostly just test the same
        // "garbage in, no usable geometry" path every time).
        private static readonly Gen<byte[]> CorruptedObjFiles =
            Gen.Int[1, 40].SelectMany(mutationCount =>
                Gen.Select(
                    Gen.Int[0, ValidBoxObj.Length - 1].Array[mutationCount],
                    Gen.Byte.Array[mutationCount])
                .Select(t =>
                {
                    (int[] positions, byte[] replacements) = t;
                    var mutated = (byte[])ValidBoxObj.Clone();
                    for (int i = 0; i < positions.Length; i++)
                    {
                        mutated[positions[i]] = replacements[i];
                    }

                    return mutated;
                }));

        [Test]
        public void Decompose_never_throws_and_always_exits_with_a_documented_code_on_corrupt_OBJ_input()
        {
            CorruptedObjFiles.Sample(bytes =>
            {
                string inputPath = Path.Combine(Path.GetTempPath(), $"hf-fuzz-{Guid.NewGuid():N}.obj");
                string outputPath = Path.Combine(Path.GetTempPath(), $"hf-fuzz-{Guid.NewGuid():N}.json");
                File.WriteAllBytes(inputPath, bytes);

                TextWriter originalOut = Console.Out;
                TextWriter originalError = Console.Error;
                Console.SetOut(TextWriter.Null);
                Console.SetError(TextWriter.Null);

                try
                {
                    int exitCode = Program.Main(new[] { "decompose", inputPath, "--out", outputPath });

                    // 0-3 are CliOptions.HelpText's own documented exit codes; anything else would
                    // mean an undocumented path, and an uncaught exception escaping Program.Main
                    // (the actual failure this test is mainly looking for) fails the trial on its own,
                    // without reaching this assertion at all.
                    Assert.That(exitCode, Is.InRange(0, 3));
                }
                finally
                {
                    Console.SetOut(originalOut);
                    Console.SetError(originalError);
                    File.Delete(inputPath);
                    File.Delete(outputPath);
                }
            // Single-threaded: Console.SetOut/SetError is global, per-process state, and this body
            // mutates it around each call - safe only if trials never overlap. 200 trials, not
            // thousands: DESIGN.md calls for "a short fuzz loop" here specifically, and each trial
            // that reaches LibreMetaverse's own ObjLoader.LoadWithDiagnostics logs its parse failure
            // through a sink this test's Console redirection does not reach (not Console.Out/Error -
            // confirmed by it still appearing in test output despite the redirection around it),
            // so a large trial count mostly buys log noise, not meaningfully more coverage of this
            // mutation space.
            }, iter: 200, threads: 1);
        }
    }
}
