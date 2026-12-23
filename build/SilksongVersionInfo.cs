using Fallout.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace _build;

[TypeConverter(typeof(Converter))]
public record SilksongVersionInfo
{
    public const uint STEAM_APPID = 1030300;
    public const uint STEAM_DEPOT_ID_WINDOWS = 1030301;
    public const uint STEAM_DEPOT_ID_MAC = 1030302;
    public const uint STEAM_DEPOT_ID_LINUX = 1030303;

    public static IEnumerable<SilksongVersionInfo> AllVersions => [
        .. typeof(SilksongVersionInfo).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(x => x.FieldType == typeof(SilksongVersionInfo))
            .Select(x => (SilksongVersionInfo)x.GetValue(null))
    ];
    public static IEnumerable<string> AllVersionStrings => AllVersions.Select(x => x.Version);

    public required string Version { get; init; }
    public required ulong WindowsManifestId { get; init; }
    public required ulong MacManifestId { get; init; }
    public required ulong LinuxManifestId { get; init; }

    public static readonly SilksongVersionInfo _1_0_28324 = new()
    {
        Version = "1.0.28324",
        WindowsManifestId = 3229726349000518284,
        MacManifestId = 1365730835793684614,
        LinuxManifestId = 8384590172287463475
    };

    public static readonly SilksongVersionInfo _1_0_28497 = new()
    {
        Version = "1.0.28497",
        WindowsManifestId = 539129767115354441,
        MacManifestId = 8670159430480702509,
        LinuxManifestId = 6701825740120558137
    };

    public static readonly SilksongVersionInfo _1_0_28561 = new()
    {
        Version = "1.0.28561",
        WindowsManifestId = 8642535143474926050,
        MacManifestId = 9022715293716759452,
        LinuxManifestId = 6373658714389144408
    };

    public static readonly SilksongVersionInfo _1_0_28650 = new()
    {
        Version = "1.0.28650",
        WindowsManifestId = 3900764848237536293,
        MacManifestId = 7832939953657548180,
        LinuxManifestId = 7495630131038458486
    };

    // note: win and mac have the patch for CVE-2025-59489 on 2025-10-03.
    //       linux did not get the patch and is on the release from 2025-09-24.
    //       the CVE patch contains no other changes aside from the patch.
    public static readonly SilksongVersionInfo _1_0_28714 = new()
    {
        Version = "1.0.28714",
        WindowsManifestId = 5977483240701257214,
        MacManifestId = 7917356342743942630,
        LinuxManifestId = 1617544312110692774
    };

    public static readonly SilksongVersionInfo _1_0_28891 = new()
    {
        Version = "1.0.28891",
        WindowsManifestId = 3690203822520536668,
        MacManifestId = 2374057204384257562,
        LinuxManifestId = 5954103139200615141
    };

    public static readonly SilksongVersionInfo _1_0_29242 = new()
    {
        Version = "1.0.29242",
        WindowsManifestId = 426651197780377263,
        MacManifestId = 2058007571598677908,
        LinuxManifestId = 8078874762924599313
    };

    public static readonly SilksongVersionInfo _1_0_29315 = new()
    {
        Version = "1.0.29315",
        WindowsManifestId = 3545882420322545098,
        MacManifestId = 7345001466169537628,
        LinuxManifestId = 4349246050376532986
    };

    public static readonly SilksongVersionInfo _1_0_29909 = new()
    {
        Version = "1.0.29909",
        WindowsManifestId = 3853982342899707391,
        MacManifestId = 8626896570586771768,
        LinuxManifestId = 2218100490558811317
    };

    public static readonly SilksongVersionInfo _1_0_29926 = new()
    {
        Version = "1.0.29926",
        WindowsManifestId = 3703686001292550981,
        MacManifestId = 4837712425280970616,
        LinuxManifestId = 6891565886978421564
    };

    public static readonly SilksongVersionInfo _1_0_29980 = new()
    {
        Version = "1.0.29980",
        WindowsManifestId = 468692862190470536,
        MacManifestId = 4899622998101152532,
        LinuxManifestId = 7780372375671997910
    };

    public static readonly SilksongVersionInfo _1_0_30000 = new()
    {
        Version = "1.0.30000",
        WindowsManifestId = 4421626056705534276,
        MacManifestId = 4136280015582261500,
        LinuxManifestId = 7921642076658611197
    };

    // Sea of Sorrow launch patch
    public static readonly SilksongVersionInfo _1_1_33339 = new()
    {
        Version = "1.1.33339",
        WindowsManifestId = 2689580834018581904,
        MacManifestId = 4451388734196514223,
        LinuxManifestId = 2072692337956276794
    };

    public static readonly SilksongVersionInfo _1_1_33404 = new() 
    { 
        Version = "1.1.33404", 
        WindowsManifestId = 4033735316305741010, 
        MacManifestId = 3003384247926749078, 
        LinuxManifestId = 1575374219702122671 
    };

    public static readonly SilksongVersionInfo _1_1_33502 = new() 
    { 
        Version = "1.1.33502", 
        WindowsManifestId = 1359519868171304170, 
        MacManifestId = 6133603545046904024, 
        LinuxManifestId = 6884175362890901587 
    };

    public sealed override string ToString() => Version;
    public string ToDetailedString()
    {
        StringBuilder sb = new();
        sb.Append("{ ");
        PrintMembers(sb);
        sb.Append(" }");
        return sb.ToString();
    }
    public static implicit operator string(SilksongVersionInfo v) => v.Version;

    public class Converter : TypeConverter
    {
        public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType)
        {
            return sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
        }

        public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value)
        {
            if (value is string str)
            {
                List<SilksongVersionInfo> matches = [.. AllVersions.Where(v => v.Version == str)];
                Assert.HasSingleItem(matches);
                return matches[0];
            }
            return base.ConvertFrom(context, culture, value);
        }
    }
}
