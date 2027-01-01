using System;
using System.Collections.Generic;

namespace HullForge.Geometry
{
    /// <summary>A mesh failed validation and <see cref="MeshRepairOptions"/> did not allow repairing it.</summary>
    public sealed class MeshValidationException : Exception
    {
        /// <summary>Constructs the exception with the diagnostic(s) that caused it.</summary>
        public MeshValidationException(string message, IReadOnlyList<MeshDiagnostic> diagnostics)
            : base(message)
        {
            Diagnostics = diagnostics;
        }

        /// <summary>What was wrong with the mesh.</summary>
        public IReadOnlyList<MeshDiagnostic> Diagnostics { get; }
    }
}
