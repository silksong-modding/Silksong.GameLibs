using ICSharpCode.Decompiler.Documentation;
using ICSharpCode.Decompiler.Metadata;
using ICSharpCode.Decompiler.TypeSystem;
using Serilog;
using System.Collections.Generic;
using System.IO;
using System.Reflection.PortableExecutable;

namespace _build.Diffs;

/// <summary>
/// Loads assembly metadata into an <see cref="ApiSnapshot"/> using ILSpy's type system. No method bodies are decompiled.
/// </summary>
public static class ApiLoader
{
    /// <param name="name">A display name for the snapshot, such as the game version.</param>
    /// <param name="assemblyPaths">The managed assemblies whose API should be captured.</param>
    /// <param name="searchDirectories">Directories to resolve references from. Use one resolver per version so versions never cross-resolve.</param>
    public static ApiSnapshot Load(string name, IEnumerable<string> assemblyPaths, IEnumerable<string> searchDirectories)
    {
        ApiSnapshot snapshot = new() { Name = name };
        UniversalAssemblyResolver resolver = null;

        foreach (string path in assemblyPaths)
        {
            PEFile pe = new(path, PEStreamOptions.PrefetchMetadata);
            snapshot.Files.Add(pe);

            if (resolver == null)
            {
                resolver = new UniversalAssemblyResolver(path, throwOnError: false, pe.DetectTargetFrameworkId());
                foreach (string dir in searchDirectories)
                {
                    resolver.AddSearchDirectory(dir);
                }
            }

            // TypeSystemOptions.Default does not include OnlyPublicAPI, so non-public types and members are loaded.
            DecompilerTypeSystem ts = new(pe, resolver, TypeSystemOptions.Default);

            int typeCount = 0;
            foreach (ITypeDefinition type in ts.MainModule.TypeDefinitions)
            {
                if (IsCompilerGenerated(type))
                {
                    continue;
                }

                Dictionary<string, IMember> members = [];
                foreach (IMember member in type.Members)
                {
                    // accessors are reported through their owning property/event
                    if (member is IMethod { AccessorOwner: not null })
                    {
                        continue;
                    }
                    // backing fields, lambdas, local functions, etc. Note: not Contains('<'), explicit interface
                    // implementations are named like IEnumerable<T>.GetEnumerator and should be kept.
                    if (member.Name.StartsWith('<'))
                    {
                        continue;
                    }
                    // synthesized by the type system rather than declared, e.g. the implicit parameterless constructor
                    // of structs and enums. These have no ID string and can't change between versions.
                    if (member.MetadataToken.IsNil)
                    {
                        continue;
                    }
                    members[member.GetIdString()] = member;
                }

                if (!snapshot.Types.TryAdd(type.ReflectionName, new ApiType(type.ReflectionName, pe.Name, type, members)))
                {
                    Log.Warning("{Snapshot}: duplicate type {Type} in {Assembly}, keeping first occurrence",
                        name, type.ReflectionName, pe.Name);
                }
                typeCount++;
            }
            Log.Debug("{Snapshot}: loaded {Count} types from {Assembly}", name, typeCount, Path.GetFileName(path));
        }

        return snapshot;
    }

    private static bool IsCompilerGenerated(ITypeDefinition type)
    {
        for (ITypeDefinition t = type; t != null; t = t.DeclaringTypeDefinition)
        {
            if (t.Name.StartsWith('<') || t.HasAttribute(KnownAttribute.CompilerGenerated))
            {
                return true;
            }
        }
        return false;
    }
}
