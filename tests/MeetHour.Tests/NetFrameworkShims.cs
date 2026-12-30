#if NETFRAMEWORK
// Lets records and init-only properties compile on .NET Framework.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
#endif
