using ICSharpCode.Decompiler.TypeSystem;
using System;
using System.Collections.Generic;
using System.Linq;

namespace _build.Diffs;

public enum ChangeKind
{
    Added,
    Removed,
    Changed,
}

/// <param name="Accessibility">
/// The member's accessibility. For changed members, the more visible of the old and new accessibility, so that e.g.
/// a member made public sorts with public members.
/// </param>
/// <param name="ParameterCount">Number of parameters (new version for changed members), used to order overloads.</param>
/// <param name="Old">Display text in the old version, or null if added.</param>
/// <param name="New">Display text in the new version, or null if removed.</param>
public sealed record MemberDiff(ChangeKind Kind, SymbolKind SymbolKind, Accessibility Accessibility, string Name, int ParameterCount, string Old, string New);

/// <param name="Name">The type's name within its namespace, e.g. <c>Outer.Inner&lt;T&gt;</c>.</param>
/// <param name="Old">Declaration in the old version, or null if added.</param>
/// <param name="New">Declaration in the new version, or null if removed.</param>
/// <param name="Notes">Changes not visible in the declaration, such as moving between assemblies.</param>
/// <param name="Members">Member changes. Empty for added and removed types, which are reported whole.</param>
/// <param name="MemberCount">Number of members in the type for added/removed types.</param>
public sealed record TypeDiff(
    ChangeKind Kind,
    string Key,
    string Namespace,
    string Name,
    string Old,
    string New,
    IReadOnlyList<string> Notes,
    IReadOnlyList<MemberDiff> Members,
    int MemberCount);

/// <param name="Kind">Added or Removed if the namespace exists only on one side, otherwise Changed.</param>
public sealed record NamespaceDiff(ChangeKind Kind, string Name, IReadOnlyList<TypeDiff> Types);

public sealed record ApiDiff(string OldName, string NewName, IReadOnlyList<NamespaceDiff> Namespaces)
{
    public IEnumerable<TypeDiff> Types => Namespaces.SelectMany(n => n.Types);
    public IEnumerable<MemberDiff> Members => Types.SelectMany(t => t.Members);
}

/// <summary>
/// Hierarchical keyed set difference: types are matched by key across the whole snapshot, then members are matched by key
/// within each matched type. A type present on only one side is reported whole without recursing into members.
/// </summary>
public static class ApiDiffer
{
    public static ApiDiff Diff(ApiSnapshot oldApi, ApiSnapshot newApi)
    {
        List<TypeDiff> typeDiffs = [];
        Dictionary<string, ApiType> unmatchedOld = new(oldApi.Types);

        foreach (ApiType newType in newApi.Types.Values)
        {
            if (unmatchedOld.Remove(newType.Key, out ApiType oldType))
            {
                TypeDiff diff = DiffMatchedTypes(oldType, newType);
                if (diff != null)
                {
                    typeDiffs.Add(diff);
                }
            }
            else
            {
                typeDiffs.Add(WholeType(ChangeKind.Added, newType));
            }
        }
        foreach (ApiType oldType in unmatchedOld.Values)
        {
            typeDiffs.Add(WholeType(ChangeKind.Removed, oldType));
        }

        HashSet<string> oldNamespaces = [.. oldApi.Types.Values.Select(t => t.Namespace)];
        HashSet<string> newNamespaces = [.. newApi.Types.Values.Select(t => t.Namespace)];

        List<NamespaceDiff> namespaces = typeDiffs
            .GroupBy(t => t.Namespace)
            .Select(g => new NamespaceDiff(
                (oldNamespaces.Contains(g.Key), newNamespaces.Contains(g.Key)) switch
                {
                    (false, true) => ChangeKind.Added,
                    (true, false) => ChangeKind.Removed,
                    _ => ChangeKind.Changed,
                },
                g.Key,
                [.. g.OrderBy(t => t.Name, StringComparer.Ordinal)]))
            .OrderBy(n => n.Name, StringComparer.Ordinal)
            .ToList();

        return new ApiDiff(oldApi.Name, newApi.Name, namespaces);
    }

    private static TypeDiff WholeType(ChangeKind kind, ApiType type)
    {
        string decl = ApiSignatures.ForDisplay(type.Definition);
        return new TypeDiff(
            kind,
            type.Key,
            type.Namespace,
            ApiSignatures.TypeName(type.Definition),
            kind == ChangeKind.Added ? null : decl,
            kind == ChangeKind.Added ? decl : null,
            [],
            [],
            type.Members.Count);
    }

    /// <returns>The diff, or null if nothing changed.</returns>
    private static TypeDiff DiffMatchedTypes(ApiType oldType, ApiType newType)
    {
        List<string> notes = [];
        if (oldType.Assembly != newType.Assembly)
        {
            notes.Add($"Moved from {oldType.Assembly} to {newType.Assembly}");
        }

        List<MemberDiff> members = DiffMembers(oldType, newType);
        bool declarationChanged = ApiSignatures.ForComparison(oldType.Definition) != ApiSignatures.ForComparison(newType.Definition);

        if (!declarationChanged && notes.Count == 0 && members.Count == 0)
        {
            return null;
        }

        return new TypeDiff(
            ChangeKind.Changed,
            newType.Key,
            newType.Namespace,
            ApiSignatures.TypeName(newType.Definition),
            ApiSignatures.ForDisplay(oldType.Definition),
            ApiSignatures.ForDisplay(newType.Definition),
            notes,
            members,
            newType.Members.Count);
    }

    private static List<MemberDiff> DiffMembers(ApiType oldType, ApiType newType)
    {
        List<MemberDiff> result = [];
        Dictionary<string, IMember> unmatchedOld = new(oldType.Members);
        List<IMember> added = [];

        foreach ((string key, IMember newMember) in newType.Members)
        {
            if (unmatchedOld.Remove(key, out IMember oldMember))
            {
                if (ApiSignatures.ForComparison(oldMember) != ApiSignatures.ForComparison(newMember))
                {
                    result.Add(Changed(oldMember, newMember));
                }
            }
            else
            {
                added.Add(newMember);
            }
        }
        List<IMember> removed = [.. unmatchedOld.Values];

        PairOverloads(removed, added, result);

        result.AddRange(added.Select(m => new MemberDiff(
            ChangeKind.Added,
            m.SymbolKind,
            m.Accessibility,
            m.Name,
            ParameterCount(m),
            null,
            ApiSignatures.ForDisplay(m)))
        );
        result.AddRange(removed.Select(m => new MemberDiff(
            ChangeKind.Removed,
            m.SymbolKind,
            m.Accessibility,
            m.Name,
            ParameterCount(m),
            ApiSignatures.ForDisplay(m),
            null))
        );

        // most visible first, then grouped by kind like a declaration would be, then by name, then overloads by increasing
        // parameter count. A changed member is a single entry, so its old and new lines are always adjacent.
        result.Sort((a, b) =>
        {
            int c = VisibilityOrder(a.Accessibility).CompareTo(VisibilityOrder(b.Accessibility));
            if (c == 0) c = KindOrder(a.SymbolKind).CompareTo(KindOrder(b.SymbolKind));
            if (c == 0) c = StringComparer.Ordinal.Compare(a.Name, b.Name);
            if (c == 0) c = a.ParameterCount.CompareTo(b.ParameterCount);
            if (c == 0) c = StringComparer.Ordinal.Compare(a.Old ?? a.New, b.Old ?? b.New);
            return c;
        });
        return result;
    }

    /// <summary>
    /// When a parameter list changes, the member key changes too, producing a removal and an addition. Within each group of
    /// leftover members sharing a name and symbol kind, pair removed and added members whose parameter type lists are
    /// similar, and report each pair as a single change. Unpaired members stay as additions and removals.
    /// </summary>
    /// <remarks>
    /// Similarity is the edit distance (insert/delete/substitute) between the parameter type lists. A pair is a candidate
    /// only if at most half of the longer list differs. Candidates are taken greedily from the lowest distance, preferring
    /// pairs with the same return type on ties. Afterwards, if exactly one removed and one added member remain in the group,
    /// they are paired regardless of similarity.
    /// </remarks>
    private static void PairOverloads(List<IMember> removed, List<IMember> added, List<MemberDiff> result)
    {
        static (SymbolKind, string) Group(IMember m) => (m.SymbolKind, m.Name);

        Dictionary<(SymbolKind, string), List<IMember>> removedByGroup = removed
            .GroupBy(Group)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (IGrouping<(SymbolKind, string), IMember> addedGroup in added.GroupBy(Group).ToList())
        {
            if (!removedByGroup.TryGetValue(addedGroup.Key, out List<IMember> removedGroup))
            {
                continue;
            }

            var candidates = new List<(int Distance, bool ReturnTypeDiffers, int OldIndex, int NewIndex)>();
            List<IMember> newGroup = [.. addedGroup];
            for (int i = 0; i < removedGroup.Count; i++)
            {
                string[] oldParams = ParameterTypes(removedGroup[i]);
                for (int j = 0; j < newGroup.Count; j++)
                {
                    string[] newParams = ParameterTypes(newGroup[j]);
                    int distance = EditDistance(oldParams, newParams);
                    if (distance * 2 <= Math.Max(oldParams.Length, newParams.Length))
                    {
                        bool returnTypeDiffers = removedGroup[i].ReturnType.ReflectionName != newGroup[j].ReturnType.ReflectionName;
                        candidates.Add((distance, returnTypeDiffers, i, j));
                    }
                }
            }

            // tuple ordering: lowest distance, then same return type, then declaration order for determinism
            candidates.Sort();
            HashSet<int> usedOld = [];
            HashSet<int> usedNew = [];
            void Pair(int i, int j)
            {
                usedOld.Add(i);
                usedNew.Add(j);
                removed.Remove(removedGroup[i]);
                added.Remove(newGroup[j]);
                result.Add(Changed(removedGroup[i], newGroup[j]));
            }

            foreach ((_, _, int i, int j) in candidates)
            {
                if (!usedOld.Contains(i) && !usedNew.Contains(j))
                {
                    Pair(i, j);
                }
            }

            // If exactly one old and one new member are left over, nothing else could match either of them, so treat them
            // as the same member regardless of similarity. This also covers groups that were 1:1 to begin with.
            if (removedGroup.Count - usedOld.Count == 1 && newGroup.Count - usedNew.Count == 1)
            {
                Pair(Enumerable.Range(0, removedGroup.Count).Single(i => !usedOld.Contains(i)),
                     Enumerable.Range(0, newGroup.Count).Single(j => !usedNew.Contains(j)));
            }
        }
    }

    private static string[] ParameterTypes(IMember member) => member is IParameterizedMember p
        ? [.. p.Parameters.Select(x => x.Type.ReflectionName)] // by-ref parameters carry a trailing '&'
        : [];

    private static int ParameterCount(IMember member) => member is IParameterizedMember p ? p.Parameters.Count : 0;

    /// <summary>Levenshtein distance between two sequences.</summary>
    private static int EditDistance(string[] a, string[] b)
    {
        int[] previous = new int[b.Length + 1];
        int[] current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++)
        {
            previous[j] = j;
        }
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int substitution = previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1);
                current[j] = Math.Min(substitution, Math.Min(previous[j], current[j - 1]) + 1);
            }
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }

    private static MemberDiff Changed(IMember oldMember, IMember newMember) => new(
        ChangeKind.Changed,
        newMember.SymbolKind,
        VisibilityOrder(oldMember.Accessibility) < VisibilityOrder(newMember.Accessibility) ? oldMember.Accessibility : newMember.Accessibility,
        newMember.Name,
        ParameterCount(newMember),
        ApiSignatures.ForDisplay(oldMember),
        ApiSignatures.ForDisplay(newMember));

    private static int VisibilityOrder(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => 0,
        Accessibility.ProtectedOrInternal => 1,
        Accessibility.Protected => 2,
        Accessibility.Internal => 3,
        Accessibility.ProtectedAndInternal => 4,
        Accessibility.Private => 5,
        _ => 6,
    };

    private static int KindOrder(SymbolKind kind) => kind switch
    {
        SymbolKind.Field => 0,
        SymbolKind.Property or SymbolKind.Indexer => 1,
        SymbolKind.Event => 2,
        SymbolKind.Constructor => 3,
        SymbolKind.Method => 4,
        SymbolKind.Operator => 5,
        _ => 6,
    };
}
