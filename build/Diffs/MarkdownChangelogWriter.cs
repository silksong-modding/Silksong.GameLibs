using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace _build.Diffs;

/// <summary>
/// Renders an <see cref="ApiDiff"/> as Markdown: a summary table, then one section per namespace. Changed types get a
/// <c>diff</c> code block so hosts that highlight diffs show removals and additions in color.
/// </summary>
public static class MarkdownChangelogWriter
{
    private const string GlobalNamespace = "`global::`";
    private const string Indent = "    ";

    public static string Write(ApiDiff diff)
    {
        StringBuilder sb = new();
        sb.AppendLine($"# API changes: {diff.OldName} → {diff.NewName}");
        sb.AppendLine();
        sb.AppendLine("Covers all declared types and members at every accessibility, excluding compiler-generated code. "
            + "Method bodies are not compared.");
        sb.AppendLine();
        WriteSummary(sb, diff);

        foreach (NamespaceDiff ns in diff.Namespaces)
        {
            WriteNamespace(sb, ns);
        }
        return sb.ToString();
    }

    private static void WriteSummary(StringBuilder sb, ApiDiff diff)
    {
        static string Row(string label, IEnumerable<ChangeKind> kinds, bool ignoreChanges = false)
        {
            ILookup<ChangeKind, ChangeKind> lookup = kinds.ToLookup(k => k);
            return $"| {label} | {lookup[ChangeKind.Added].Count()} | {lookup[ChangeKind.Removed].Count()} | {(ignoreChanges ? "N/A" : lookup[ChangeKind.Changed].Count())} |";
        }

        sb.AppendLine("| | Added | Removed | Changed |");
        sb.AppendLine("|---|---:|---:|---:|");
        sb.AppendLine(Row("Namespaces", diff.Namespaces.Select(n => n.Kind), ignoreChanges: true));
        sb.AppendLine(Row("Types", diff.Types.Select(t => t.Kind)));
        sb.AppendLine(Row("Members", diff.Members.Select(m => m.Kind)));
        sb.AppendLine();
    }

    private static void WriteNamespace(StringBuilder sb, NamespaceDiff ns)
    {
        string name = string.IsNullOrEmpty(ns.Name) ? GlobalNamespace : $"`{ns.Name}`";
        string suffix = ns.Kind switch
        {
            ChangeKind.Added => " (new)",
            ChangeKind.Removed => " (removed)",
            _ => "",
        };
        sb.AppendLine($"## {name} namespace{suffix}");
        sb.AppendLine();
        sb.AppendLine(Capitalize(Summarize(ns.Types.Select(t => t.Kind), "type")) + ".");
        sb.AppendLine();

        WriteTypeList(sb, "Added types", ns.Types.Where(t => t.Kind == ChangeKind.Added), t => t.New);
        WriteTypeList(sb, "Removed types", ns.Types.Where(t => t.Kind == ChangeKind.Removed), t => t.Old);

        List<TypeDiff> changed = [.. ns.Types.Where(t => t.Kind == ChangeKind.Changed)];
        if (changed.Count > 0)
        {
            sb.AppendLine("### Changed types");
            sb.AppendLine();
            foreach (TypeDiff type in changed)
            {
                WriteChangedType(sb, type);
            }
        }
    }

    private static void WriteTypeList(StringBuilder sb, string heading, IEnumerable<TypeDiff> types, System.Func<TypeDiff, string> declaration)
    {
        List<TypeDiff> list = [.. types];
        if (list.Count == 0)
        {
            return;
        }
        sb.AppendLine($"### {heading}");
        sb.AppendLine();
        foreach (TypeDiff type in list)
        {
            string members = type.MemberCount == 1 ? "1 member" : $"{type.MemberCount} members";
            sb.AppendLine($"- **{Escape(type.Name)}**: `{declaration(type)}` ({members})");
        }
        sb.AppendLine();
    }

    private static void WriteChangedType(StringBuilder sb, TypeDiff type)
    {
        sb.AppendLine($"#### {Escape(type.Name)}");
        sb.AppendLine();

        List<string> summary = [];
        if (type.Old != type.New)
        {
            summary.Add("declaration changed");
        }
        if (type.Members.Count > 0)
        {
            summary.Add(Summarize(type.Members.Select(m => m.Kind), "member"));
        }
        summary.AddRange(type.Notes);
        sb.AppendLine(Capitalize(string.Join("; ", summary)) + ".");
        sb.AppendLine();

        sb.AppendLine("```diff");
        if (type.Old != type.New)
        {
            sb.AppendLine($"- {type.Old}");
            sb.AppendLine($"+ {type.New}");
        }
        else
        {
            sb.AppendLine($"  {type.New}");
        }
        foreach (MemberDiff member in type.Members)
        {
            if (member.Old != null)
            {
                sb.AppendLine($"-{Indent}{member.Old}");
            }
            if (member.New != null)
            {
                sb.AppendLine($"+{Indent}{member.New}");
            }
        }
        sb.AppendLine("```");
        sb.AppendLine();
    }

    /// <summary>E.g. "2 added, 1 changed types". Zero counts are omitted.</summary>
    private static string Summarize(IEnumerable<ChangeKind> kinds, string noun)
    {
        ILookup<ChangeKind, ChangeKind> lookup = kinds.ToLookup(k => k);
        List<string> parts = [];
        foreach ((ChangeKind kind, string verb) in new[] { (ChangeKind.Added, "added"), (ChangeKind.Removed, "removed"), (ChangeKind.Changed, "changed") })
        {
            int count = lookup[kind].Count();
            if (count > 0)
            {
                parts.Add($"{count} {verb}");
            }
        }
        int total = lookup.Sum(g => g.Count());
        return string.Join(", ", parts) + (total == 1 ? $" {noun}" : $" {noun}s");
    }

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string Escape(string text) => text.Replace("<", "\\<").Replace(">", "\\>");
}
