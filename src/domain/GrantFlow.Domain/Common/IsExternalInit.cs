// ReSharper disable once CheckNamespace
namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Compiler shim that enables C# <c>init</c>-only setters and positional records on
    /// netstandard2.0, which predates this type in the base class library.
    /// </summary>
    /// <remarks>
    /// This is the standard, documented polyfill. It is never referenced at runtime — the
    /// compiler only requires the type to exist in order to emit an init accessor. Keeping
    /// it lets the domain layer use modern immutable modelling while still loading inside
    /// the .NET Framework 4.6.2 Dataverse plugin sandbox.
    /// </remarks>
    internal static class IsExternalInit
    {
    }
}
