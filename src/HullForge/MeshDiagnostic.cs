namespace HullForge
{
    /// <summary>Severity of a <see cref="MeshDiagnostic"/>.</summary>
    public enum MeshDiagnosticSeverity
    {
        /// <summary>Worth knowing; nothing was wrong with the mesh.</summary>
        Info,

        /// <summary>Something was fixed, or something risky was left as is.</summary>
        Warning,

        /// <summary>The mesh could not be used as given.</summary>
        Error,
    }

    /// <summary>One finding from mesh validation, repair, or decomposition.</summary>
    public sealed class MeshDiagnostic
    {
        /// <summary>Constructs a diagnostic directly from its fields.</summary>
        public MeshDiagnostic(MeshDiagnosticSeverity severity, string code, string message)
        {
            Severity = severity;
            Code = code;
            Message = message;
        }

        /// <summary>How serious this finding is.</summary>
        public MeshDiagnosticSeverity Severity { get; }

        /// <summary>A stable identifier for the kind of finding, e.g. "NonFiniteVertex".</summary>
        public string Code { get; }

        /// <summary>A human-readable description of this finding.</summary>
        public string Message { get; }

        /// <summary>"[Severity] Code: Message".</summary>
        public override string ToString() => $"[{Severity}] {Code}: {Message}";
    }
}
