// init accessors and record types emit a modreq against this type; it ships
// in the BCL from net5.0 onward and must be supplied on older targets.
#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
#endif
