using ICSharpCode.Decompiler.Metadata;
using ICSharpCode.Decompiler.TypeSystem;
using System;
using System.Collections.Generic;

namespace _build.Diffs;

/// <summary>
/// The declared API surface (all accessibilities, minus compiler-generated artifacts) of one version of a set of assemblies.
/// Holds the underlying metadata files open, so dispose once diffing is done.
/// </summary>
public sealed class ApiSnapshot : IDisposable
{
    public required string Name { get; init; }
    public List<PEFile> Files { get; } = [];

    /// <summary>All types across all loaded assemblies, keyed by <see cref="ApiType.Key"/>.</summary>
    public Dictionary<string, ApiType> Types { get; } = [];

    public void Dispose()
    {
        foreach (PEFile f in Files)
        {
            f.Dispose();
        }
    }
}

/// <param name="Key">
/// Identity of the type: its reflection name (e.g. <c>Ns.Outer+Inner`1</c>). Deliberately excludes the assembly name so that a
/// type moving between assemblies is reported as a change rather than a removal plus an addition.
/// </param>
/// <param name="Assembly">The name of the assembly declaring the type.</param>
/// <param name="Members">The type's declared members, keyed by documentation comment ID (e.g. <c>M:Ns.T.Foo(System.Int32)</c>).</param>
public sealed record ApiType(string Key, string Assembly, ITypeDefinition Definition, IReadOnlyDictionary<string, IMember> Members)
{
    public string Namespace => Definition.Namespace;
}
