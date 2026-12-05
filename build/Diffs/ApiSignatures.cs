using ICSharpCode.Decompiler.CSharp.OutputVisitor;
using ICSharpCode.Decompiler.Output;
using ICSharpCode.Decompiler.TypeSystem;
using System.Collections.Generic;
using System.Linq;

namespace _build.Diffs;

/// <summary>
/// Renders declarations (no bodies) as C#-like text. Rendered text is used both to detect changes between matched
/// symbols and as the before/after text in the changelog.
/// </summary>
public static class ApiSignatures
{
    private const ConversionFlags DeclarationFlags =
        ConversionFlags.ShowAccessibility
        | ConversionFlags.UsePrivateProtectedAccessibility
        | ConversionFlags.ShowModifiers
        | ConversionFlags.ShowDefinitionKeyword
        | ConversionFlags.ShowReturnType
        | ConversionFlags.ShowParameterList
        | ConversionFlags.ShowParameterModifiers
        | ConversionFlags.ShowParameterDefaultValues
        | ConversionFlags.ShowTypeParameterList
        | ConversionFlags.ShowTypeParameterVarianceModifier
        | ConversionFlags.ShowBody // property/event accessor lists, e.g. { get; private set; }
        | ConversionFlags.UseNullableSpecifierForValueTypes
        | ConversionFlags.SupportInitAccessors
        | ConversionFlags.SupportRecordClasses
        | ConversionFlags.SupportRecordStructs
        | ConversionFlags.SupportUnsignedRightShift
        | ConversionFlags.SupportOperatorChecked;

    // Parameter names are part of the declaration: Harmony patches can inject arguments by parameter name, so a rename can
    // break mods. Comparison and display currently render identically, but are kept separate so they can diverge in the future.
    private static readonly CSharpAmbience declarationAmbience = new() { ConversionFlags = DeclarationFlags | ConversionFlags.ShowParameterNames };
    private static readonly CSharpAmbience nameAmbience = new() { ConversionFlags = ConversionFlags.ShowDeclaringType | ConversionFlags.ShowTypeParameterList };
    private static readonly CSharpAmbience typeRefAmbience = new() { ConversionFlags = ConversionFlags.ShowTypeParameterList | ConversionFlags.UseNullableSpecifierForValueTypes };

    /// <summary>The type's name within its namespace, including declaring types and type parameters, e.g. <c>Outer.Inner&lt;T&gt;</c>.</summary>
    public static string TypeName(ITypeDefinition type) => nameAmbience.ConvertSymbol(type);

    /// <summary>The text used to decide whether two matched symbols differ.</summary>
    public static string ForComparison(IEntity entity) => Render(entity, declarationAmbience);

    /// <summary>The text shown to readers.</summary>
    public static string ForDisplay(IEntity entity) => Render(entity, declarationAmbience);

    private static string Render(IEntity entity, CSharpAmbience ambience)
    {
        // enum values render as fields ("public const MyEnum A = 1;"), show them as they're declared instead
        if (entity is IField { IsConst: true, DeclaringTypeDefinition.Kind: TypeKind.Enum } enumValue)
        {
            return $"{enumValue.Name} = {FormatConstant(enumValue.GetConstantValue())},";
        }

        string text = ambience.ConvertSymbol(entity).Trim();
        switch (entity)
        {
            case ITypeDefinition type:
                List<string> bases = BaseTypes(type).ToList();
                if (bases.Count > 0)
                {
                    text += " : " + string.Join(", ", bases);
                }
                break;
            case IField { IsConst: true } field when !text.Contains('='):
                text = text.TrimEnd(';') + " = " + FormatConstant(field.GetConstantValue()) + ";";
                break;
            case IProperty property:
                // CSharpAmbience always prints "{ get; set; }" without accessor accessibility, which would hide
                // changes like "{ get; private set; }" -> "{ get; set; }"
                int body = text.LastIndexOf(" {", System.StringComparison.Ordinal);
                if (body >= 0)
                {
                    text = text[..body] + " " + AccessorList(property);
                }
                break;
        }
        return text;
    }

    private static string AccessorList(IProperty property)
    {
        List<string> accessors = [];
        void Add(IMethod accessor, string keyword)
        {
            if (accessor == null)
            {
                return;
            }
            accessors.Add(accessor.Accessibility == property.Accessibility
                ? keyword + ";"
                : $"{AccessibilityKeyword(accessor.Accessibility)} {keyword};");
        }
        Add(property.Getter, "get");
        Add(property.Setter, property.Setter?.IsInitOnly == true ? "init" : "set");
        return "{ " + string.Join(" ", accessors) + " }";
    }

    private static string AccessibilityKeyword(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Protected => "protected",
        Accessibility.Internal => "internal",
        Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected",
        Accessibility.Private => "private",
        _ => "",
    };

    private static IEnumerable<string> BaseTypes(ITypeDefinition type)
    {
        foreach (IType baseType in type.DirectBaseTypes)
        {
            // implicit bases aren't interesting
            if (baseType.IsKnownType(KnownTypeCode.Object)
                || baseType.IsKnownType(KnownTypeCode.ValueType)
                || baseType.IsKnownType(KnownTypeCode.Enum)
                || baseType.IsKnownType(KnownTypeCode.MulticastDelegate))
            {
                continue;
            }
            yield return typeRefAmbience.ConvertType(baseType);
        }
        if (type.Kind == TypeKind.Enum && !type.EnumUnderlyingType.IsKnownType(KnownTypeCode.Int32))
        {
            yield return typeRefAmbience.ConvertType(type.EnumUnderlyingType);
        }
    }

    private static string FormatConstant(object value) => value switch
    {
        null => "null",
        string s => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"",
        char c => $"'{c}'",
        bool b => b ? "true" : "false",
        float f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "f",
        double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        System.IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}
