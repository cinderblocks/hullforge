using System;
using System.Threading;

namespace HullForge.Vhacd
{
    /// <summary>A managed port of V-HACD 4.1. Stateless and thread-safe: a single instance may run any number of decompositions concurrently.</summary>
    public sealed class VhacdDecomposer : IConvexDecomposer
    {
        public string Name => "V-HACD";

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

            throw new NotImplementedException("Ported across milestones M2 through M7.");
        }
    }
}
