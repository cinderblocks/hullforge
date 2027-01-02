using System;
using System.Collections.Generic;
using System.Numerics;

namespace HullForge.LibreMetaverse
{
    /// <summary>What goes into one mesh asset's physics_convex block: a base hull and, optionally, a decomposition.</summary>
    public sealed class PhysicsDecomposition
    {
        /// <summary>Wraps an already-built base hull and decomposition; neither is validated until <see cref="Validate"/> is called.</summary>
        public PhysicsDecomposition(IReadOnlyList<Vector3> baseHull, IReadOnlyList<IReadOnlyList<Vector3>> hulls)
        {
            BaseHull = baseHull;
            Hulls = hulls;
        }

        /// <summary>4 to 256 points, wrapping the whole shape in a single hull.</summary>
        public IReadOnlyList<Vector3> BaseHull { get; }

        /// <summary>0 to 256 hulls, each with 4 to 256 points.</summary>
        public IReadOnlyList<IReadOnlyList<Vector3>> Hulls { get; }

        /// <summary>Throws with a message naming the limit from <see cref="MeshPhysicsLimits"/> that is exceeded.</summary>
        public void Validate()
        {
            if (BaseHull.Count < MeshPhysicsLimits.MinVerticesPerHull || BaseHull.Count > MeshPhysicsLimits.MaxVerticesPerHull)
            {
                throw new InvalidOperationException(
                    $"Base hull has {BaseHull.Count} points; must be between {MeshPhysicsLimits.MinVerticesPerHull} and {MeshPhysicsLimits.MaxVerticesPerHull}.");
            }

            if (Hulls.Count > MeshPhysicsLimits.MaxHulls)
            {
                throw new InvalidOperationException(
                    $"Decomposition has {Hulls.Count} hulls; the grid accepts at most {MeshPhysicsLimits.MaxHulls}.");
            }

            for (int i = 0; i < Hulls.Count; i++)
            {
                int count = Hulls[i].Count;
                if (count < MeshPhysicsLimits.MinVerticesPerHull || count > MeshPhysicsLimits.MaxVerticesPerHull)
                {
                    throw new InvalidOperationException(
                        $"Hull {i} has {count} points; must be between {MeshPhysicsLimits.MinVerticesPerHull} and {MeshPhysicsLimits.MaxVerticesPerHull}.");
                }
            }
        }
    }
}
