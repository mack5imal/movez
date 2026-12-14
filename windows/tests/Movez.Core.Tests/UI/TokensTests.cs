using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Movez.Core.Tests.Routine;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.Tests.UI;

/// <summary>
/// The palette, radii, shadows and metrics, held to the handoff as the Mac's tests hold them, and
/// held to <c>Tokens.swift</c> itself: every token the Mac declares is read from its source and
/// found here under the same name with the same value.
/// </summary>
public sealed partial class TokensTests
{
    private static void AssertRgb(MovezColor color, int red, int green, int blue, double alpha = 1)
    {
        var components = color.Rgb255;
        Assert.Equal(red, components.Red);
        Assert.Equal(green, components.Green);
        Assert.Equal(blue, components.Blue);
        Assert.Equal(alpha, color.Alpha, 3);
    }

    [Fact]
    public void testHexColoursMatchTheHandoff()
    {
        Assert.Equal("#08161f", Tokens.Ink.HexString);
        Assert.Equal("#7fc8b7", Tokens.Accent.HexString);
        Assert.Equal("#e6f1ee", Tokens.Text.HexString);
        Assert.Equal("#a9c3c0", Tokens.Text2.HexString);
        Assert.Equal("#5a7a86", Tokens.Text3.HexString);
        Assert.Equal("#e2a45f", Tokens.Warn.HexString);
        Assert.Equal("#12283a", Tokens.PanelSolid.HexString);
    }

    [Fact]
    public void testRGBAColoursMatchTheHandoff()
    {
        AssertRgb(Tokens.Panel, 18, 42, 58, alpha: 0.92);
        AssertRgb(Tokens.PanelSmall, 18, 42, 58, alpha: 0.94);
        AssertRgb(Tokens.PanelMenu, 18, 42, 58, alpha: 0.96);
        AssertRgb(Tokens.PanelBorder, 127, 200, 183, alpha: 0.28);
        AssertRgb(Tokens.AccentTint, 127, 200, 183, alpha: 0.14);
        AssertRgb(Tokens.AccentTintSegmented, 127, 200, 183, alpha: 0.12);
        AssertRgb(Tokens.AccentTintBadge, 127, 200, 183, alpha: 0.10);
        AssertRgb(Tokens.SecondaryBorder, 127, 200, 183, alpha: 0.35);
        AssertRgb(Tokens.Rule, 127, 200, 183, alpha: 0.18);
        AssertRgb(Tokens.RuleInactive, 127, 200, 183, alpha: 0.25);
        AssertRgb(Tokens.RuleSettings, 127, 200, 183, alpha: 0.14);
        AssertRgb(Tokens.EmptyRing, 127, 200, 183, alpha: 0.25);
        AssertRgb(Tokens.Dim, 8, 22, 34, alpha: 0.86);
        AssertRgb(Tokens.RingTrack, 8, 22, 31, alpha: 0.15);
    }

    [Fact]
    public void testRadii()
    {
        Assert.Equal(36, Tokens.Radius.Overlay);
        Assert.Equal(20, Tokens.Radius.Panel);
        Assert.Equal(16, Tokens.Radius.Toast);
        Assert.Equal(12, Tokens.Radius.Menu);
        Assert.Equal(7, Tokens.Radius.Row);
        Assert.Equal(12, Tokens.Radius.Settings);
        Assert.Equal(999, Tokens.Radius.Pill);
        Assert.Equal(8, Tokens.Radius.Select);
        Assert.Equal(10, Tokens.Radius.Badge);
    }

    [Fact]
    public void testShadowsAndMetrics()
    {
        Assert.Equal(40, Tokens.Shadow.Overlay.OffsetY);
        Assert.Equal(0.5, Tokens.Shadow.Overlay.Opacity);
        Assert.Equal(24, Tokens.Shadow.Panel.OffsetY);
        Assert.Equal(0.45, Tokens.Shadow.Panel.Opacity);
        Assert.Equal(18, Tokens.Shadow.Menu.OffsetY);
        Assert.Equal(30, Tokens.Shadow.Disc.OffsetY);
        Assert.Equal(24, Tokens.BackdropBlur);

        Assert.Equal(new MovezSize(1000, 660), Tokens.Metric.OverlayCard);
        Assert.Equal(300, Tokens.Metric.OverlayDisc);
        Assert.Equal(400, Tokens.Metric.PanelWidth);
        Assert.Equal(420, Tokens.Metric.PanelWidthDeferred);
        Assert.Equal(64, Tokens.Metric.PanelDisc);
        Assert.Equal(380, Tokens.Metric.ToastWidth);
        Assert.Equal(264, Tokens.Metric.MenuWidth);
        Assert.Equal(40, Tokens.Metric.MenuDisc);
        Assert.Equal(new MovezSize(760, 700), Tokens.Metric.Settings);
        Assert.Equal(new MovezSize(38, 22), Tokens.Metric.Togglesize);
    }

    [Fact]
    public void testOpacityKeepsTheColourAndChangesOnlyTheAlpha()
    {
        var faded = Tokens.Accent.Opacity(0.5);
        Assert.Equal(Tokens.Accent.HexString, faded.HexString);
        Assert.Equal(0.5, faded.Alpha);
    }

    // The Swift source, read

    /// <summary>
    /// Every <c>static let</c> in <c>Tokens.swift</c>, evaluated from its source text, has a C#
    /// field of the same name (in PascalCase, in the same nested group) holding the same value. A
    /// token added on the Mac fails this until it is ported, and a retyped value fails it at once.
    /// </summary>
    [Fact]
    public void testEveryTokenInTokensSwiftHasItsCounterpart()
    {
        var table = SwiftTokenTable();
        Assert.True(table.Count >= 70, $"only {table.Count} tokens were read from Tokens.swift");

        var problems = new List<string>();
        foreach (var (key, expected) in table)
        {
            var field = CSharpField(key);
            if (field is null)
            {
                problems.Add($"{key}: no C# counterpart");
                continue;
            }
            var actual = field.GetValue(null);
            if (!SameValue(expected, actual))
            {
                problems.Add($"{key}: Swift {Describe(expected)}, C# {Describe(actual)}");
            }
        }

        // And nothing on this side that the Mac does not have, but the icon alphas the core keeps
        // as plain numbers beside the colours they make.
        var extras = new HashSet<string>(StringComparer.Ordinal) { "IconTrackAlpha", "IconPausedAlpha", "IconOffhoursAlpha", "IconAwayAlpha" };
        foreach (var (key, _) in CSharpTokens())
        {
            var swiftKey = SwiftKey(key);
            if (!table.ContainsKey(swiftKey) && !extras.Contains(key))
            {
                problems.Add($"{key}: not in Tokens.swift");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>The Swift token table: "accent", "Radius.panel", "Backdrop.lightBar" and so on, each evaluated.</summary>
    internal static Dictionary<string, object> SwiftTokenTable()
    {
        var path = Path.Combine(RoutineTestSupport.RepoRoot, "Sources", "movez", "UI", "DesignSystem", "Tokens.swift");
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        string? group = null;
        var inTokens = false;
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.StartsWith("enum Tokens", StringComparison.Ordinal))
            {
                inTokens = true;
                continue;
            }
            if (!inTokens)
            {
                continue;
            }
            if (line == "}")
            {
                break;
            }
            if (NestedEnum().Match(line) is { Success: true } nested)
            {
                group = nested.Groups[1].Value;
                continue;
            }
            if (line == "    }")
            {
                group = null;
                continue;
            }
            if (StaticLet().Match(line) is { Success: true } let)
            {
                var name = let.Groups[1].Value;
                var key = group is null ? name : $"{group}.{name}";
                values[key] = Evaluate(let.Groups[2].Value.Trim(), values, group);
            }
        }
        return values;
    }

    private static object Evaluate(string expression, Dictionary<string, object> known, string? group)
    {
        if (HexColour().Match(expression) is { Success: true } hex)
        {
            return MovezColor.Hex(uint.Parse(hex.Groups[1].Value.Replace("_", "", StringComparison.Ordinal), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        if (ComponentColour().Match(expression) is { Success: true } rgb)
        {
            var alpha = rgb.Groups[4].Success ? Number(rgb.Groups[4].Value) : 1;
            return new MovezColor(Number(rgb.Groups[1].Value), Number(rgb.Groups[2].Value), Number(rgb.Groups[3].Value), alpha);
        }
        if (OpacityOf().Match(expression) is { Success: true } opacity)
        {
            var baseKey = group is not null && known.ContainsKey($"{group}.{opacity.Groups[1].Value}")
                ? $"{group}.{opacity.Groups[1].Value}"
                : opacity.Groups[1].Value;
            return ((MovezColor)known[baseKey]).Opacity(Number(opacity.Groups[2].Value));
        }
        if (ShadowOf().Match(expression) is { Success: true } shadow)
        {
            return new MovezShadow(Number(shadow.Groups[1].Value), Number(shadow.Groups[2].Value), Number(shadow.Groups[3].Value));
        }
        if (SizeOf().Match(expression) is { Success: true } size)
        {
            return new MovezSize(Number(size.Groups[1].Value), Number(size.Groups[2].Value));
        }
        return Number(expression);
    }

    /// <summary>A literal, or a literal divided by a literal, as the Swift writes "18 / 255".</summary>
    private static double Number(string text)
    {
        var parts = text.Split('/', StringSplitOptions.TrimEntries);
        var value = double.Parse(parts[0].Replace("_", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
        return parts.Length == 2 ? value / double.Parse(parts[1], CultureInfo.InvariantCulture) : value;
    }

    private static FieldInfo? CSharpField(string swiftKey)
    {
        var parts = swiftKey.Split('.');
        var type = parts.Length == 2 ? typeof(Tokens).GetNestedType(parts[0], BindingFlags.Public) : typeof(Tokens);
        var name = parts[^1];
        return type?.GetField(char.ToUpperInvariant(name[0]) + name[1..], BindingFlags.Public | BindingFlags.Static);
    }

    private static IEnumerable<(string Key, FieldInfo Field)> CSharpTokens()
    {
        foreach (var field in typeof(Tokens).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            yield return (field.Name, field);
        }
        foreach (var nested in typeof(Tokens).GetNestedTypes(BindingFlags.Public))
        {
            foreach (var field in nested.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                yield return ($"{nested.Name}.{field.Name}", field);
            }
        }
    }

    private static string SwiftKey(string csharpKey)
    {
        var parts = csharpKey.Split('.');
        var name = parts[^1];
        var swiftName = char.ToLowerInvariant(name[0]) + name[1..];
        return parts.Length == 2 ? $"{parts[0]}.{swiftName}" : swiftName;
    }

    private static bool SameValue(object expected, object? actual) => (expected, actual) switch
    {
        (MovezColor a, MovezColor b) => Close(a.Red, b.Red) && Close(a.Green, b.Green) && Close(a.Blue, b.Blue) && Close(a.Alpha, b.Alpha),
        (MovezShadow a, MovezShadow b) => Close(a.Radius, b.Radius) && Close(a.OffsetY, b.OffsetY) && Close(a.Opacity, b.Opacity),
        (MovezSize a, MovezSize b) => Close(a.Width, b.Width) && Close(a.Height, b.Height),
        (double a, double b) => Close(a, b),
        _ => false,
    };

    private static bool Close(double a, double b) => Math.Abs(a - b) < 1e-12;

    private static string Describe(object? value) => value switch
    {
        MovezColor color => string.Create(CultureInfo.InvariantCulture, $"rgba({color.Red}, {color.Green}, {color.Blue}, {color.Alpha})"),
        null => "null",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    [GeneratedRegex(@"^    enum (\w+) \{$")]
    private static partial Regex NestedEnum();

    [GeneratedRegex(@"^\s+static let (\w+)(?:\s*:\s*\w+)?\s*=\s*(.+)$")]
    private static partial Regex StaticLet();

    [GeneratedRegex(@"^MovezColor\(hex:\s*0x([0-9A-Fa-f_]+)\)$")]
    private static partial Regex HexColour();

    [GeneratedRegex(@"^MovezColor\(red:\s*([^,]+),\s*green:\s*([^,]+),\s*blue:\s*([^,)]+)(?:,\s*alpha:\s*([^)]+))?\)$")]
    private static partial Regex ComponentColour();

    [GeneratedRegex(@"^(\w+)\.opacity\(([^)]+)\)$")]
    private static partial Regex OpacityOf();

    [GeneratedRegex(@"^MovezShadow\(cssBlur:\s*([^,]+),\s*offsetY:\s*([^,]+),\s*opacity:\s*([^)]+)\)$")]
    private static partial Regex ShadowOf();

    [GeneratedRegex(@"^CGSize\(width:\s*([^,]+),\s*height:\s*([^)]+)\)$")]
    private static partial Regex SizeOf();
}
