namespace HullForge
{
    /// <summary>Severity of a <see cref="MeshDiagnostic"/>.</summary>
    public enum MeshDiagnosticSeverity
    {
        Info,
        Warning,
        Error,
    }

    /// <summary>One finding from mesh validation, repair, or decomposition.</summary>
    public sealed class MeshDiagnostic
    {
        public MeshDiagnostic(MeshDiagnosticSeverity severity, string code, string message)
        {
            Severity = severity;
            Code = code;
            Message = message;
        }

        public MeshDiagnosticSeverity Severity { get; }

        /// <summary>A stable identifier for the kind of finding, e.g. "NonFiniteVertex".</summary>
        public string Code { get; }

        public string Message { get; }

        public override string ToString() => $"[{Severity}] {Code}: {Message}";
    }
}
