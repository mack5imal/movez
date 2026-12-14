using System.Collections;
using System.Globalization;
using System.Reflection;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Notice;
using Movez.Core.Scheduler;
using Movez.Core.Settings;
using Movez.Core.Signals;
using Movez.Core.Strength;
using Movez.Core.UI;

namespace Movez.Core.Tests.Parity;

/// <summary>
/// Turns a C# value into the canonical JSON the Mac app's <c>ReferenceDump</c> writes by Mirror
/// reflection, so a port's values can be compared with the reference fixtures field by field. The
/// rules are the ones each fixture's <c>format.encoding</c> object states (DECISIONS 91).
/// </summary>
/// <remarks>
/// Swift's Mirror shows only stored properties, so this reads instance fields (an auto-property's
/// backing field under the property's name) and never computed properties. A Swift label is the
/// C# name with its first letter lowered; where Swift has no label (an enum case's single
/// unlabelled payload is <c>_0</c>) or a different one, <see cref="Labels"/> says so. An abstract
/// record with nested sealed records deriving from it is a Swift enum with associated values.
/// </remarks>
public sealed class ReferenceDump
{
    /// <summary>
    /// The C# members whose Swift label is not their camel-cased name: the payloads Swift declares
    /// without a label, as in <c>case showHeadsUp(HeadsUpInfo)</c>.
    /// </summary>
    private static readonly Dictionary<(Type Type, string Member), string> Labels = new()
    {
        [(typeof(SchedulerEvent.Signals), nameof(SchedulerEvent.Signals.Snapshot))] = "_0",
        [(typeof(SchedulerEvent.SettingsChanged), nameof(SchedulerEvent.SettingsChanged.Config))] = "_0",
        [(typeof(SchedulerEvent.ToastReverse), nameof(SchedulerEvent.ToastReverse.Reversal))] = "_0",
        [(typeof(SchedulerEffect.ShowHeadsUp), nameof(SchedulerEffect.ShowHeadsUp.Info))] = "_0",
        [(typeof(SchedulerEffect.RecordHeadsUpOutcome), nameof(SchedulerEffect.RecordHeadsUpOutcome.Outcome))] = "_0",
        [(typeof(SchedulerEffect.StartFullBreak), nameof(SchedulerEffect.StartFullBreak.Plan))] = "_0",
        [(typeof(SchedulerEffect.EndFullBreak), nameof(SchedulerEffect.EndFullBreak.Outcome))] = "_0",
        [(typeof(SchedulerEffect.ShowMicroCountIn), nameof(SchedulerEffect.ShowMicroCountIn.Info))] = "_0",
        [(typeof(SchedulerEffect.RecordAbsence), nameof(SchedulerEffect.RecordAbsence.Record))] = "_0",
        [(typeof(SchedulerEffect.Chime), nameof(SchedulerEffect.Chime.Sound))] = "_0",
        [(typeof(SchedulerEffect.ShowToast), nameof(SchedulerEffect.ShowToast.Info))] = "_0",
        [(typeof(SchedulerEffect.PollingChanged), nameof(SchedulerEffect.PollingChanged.Enabled))] = "_0",
    };

    /// <summary>
    /// Types written as <c>"&lt;opaque:Name&gt;"</c> because Swift's counterpart comes from
    /// Foundation: the Mac encoder does not reflect it.
    /// </summary>
    private static readonly Dictionary<Type, string> OpaqueTypes = new()
    {
        [typeof(SchedulerCalendar)] = "Calendar",
        [typeof(TimeZoneInfo)] = "TimeZone",
        // The settings store's backend ports UserDefaults, and a subscription ports Combine's
        // AnyCancellable: the Mac writes both as framework objects.
        [typeof(InMemorySettingsBackend)] = "NSUserDefaults",
        [typeof(JsonFileSettingsBackend)] = "NSUserDefaults",
        [typeof(Cancellable)] = "AnyCancellable",
    };

    /// <summary>
    /// The files both apps load from the repository root, written as <c>"&lt;shared:Name&gt;"</c>
    /// as the Mac writes them rather than field by field.
    /// </summary>
    private static readonly Dictionary<Type, string> SharedTypes = new()
    {
        [typeof(MovementLibrary)] = "MovementLibrary",
        [typeof(StrengthLibrary)] = "StrengthLibrary",
        [typeof(HealthNotice)] = "HealthNotice",
    };

    /// <summary>
    /// Closures as the Mac writes them, <c>"&lt;opaque:Type&gt;"</c> with Swift's spelling of the
    /// function type, keyed by the C# delegate type that ports it.
    /// </summary>
    private static readonly Dictionary<Type, string> ClosureTypes = new()
    {
        [typeof(Action)] = "() -> ()",
        [typeof(Func<SettingsStore, bool>)] = "@MainActor (SettingsStore) -> Bool",
        [typeof(Func<DateTimeOffset>)] = "() -> Date",
        [typeof(Action<ModeSwitchAction>)] = "(ModeSwitchAction) -> ()",
        [typeof(Action<double>)] = "(Double) -> ()",
        [typeof(Action<SignalInjector>)] = "(SignalInjector) -> ()",
    };

    /// <summary>
    /// Swift enums with associated values that the port keeps as a struct of a case and its
    /// payload, so that they stay cheap value types: each is written as the Swift enum it ports.
    /// </summary>
    private static readonly Dictionary<Type, Func<object, ReferenceJson>> SwiftEnums = new()
    {
        [typeof(StrengthSessionTimeline.Kind)] = value => SegmentKind((StrengthSessionTimeline.Kind)value),
        [typeof(RepPacerLevel)] = value => PacerLevel((RepPacerLevel)value),
        [typeof(HeadsUpAnnouncement)] = value => Announcement((HeadsUpAnnouncement)value),
    };

    private readonly DateTimeOffset? anchor;

    /// <param name="anchor">
    /// Inside a timeline, dates are whole milliseconds since this instant; without one they are
    /// ISO-8601 in UTC with milliseconds.
    /// </param>
    public ReferenceDump(DateTimeOffset? anchor = null)
    {
        this.anchor = anchor;
    }

    public ReferenceJson Json(object? value)
    {
        if (value is null)
        {
            return ReferenceJson.Null;
        }
        var type = value.GetType();
        switch (value)
        {
            case bool flag:
                return ReferenceJson.Flag(flag);
            case string text:
                return ReferenceJson.Literal(text);
            case char character:
                return ReferenceJson.Literal(character.ToString());
            case double number:
                return SwiftDouble(number);
            case float number:
                return SwiftDouble(number);
            case DateTimeOffset date:
                return Date(date);
            case Enum:
                return ReferenceJson.Literal(Label(Enum.GetName(type, value) ?? value.ToString()!));
        }
        if (type.IsPrimitive || value is decimal)
        {
            return ReferenceJson.Number(Convert.ToString(value, CultureInfo.InvariantCulture)!);
        }
        if (OpaqueTypes.TryGetValue(type, out var opaque))
        {
            return ReferenceJson.Literal($"<opaque:{opaque}>");
        }
        if (SharedTypes.TryGetValue(type, out var shared))
        {
            return ReferenceJson.Literal($"<shared:{shared}>");
        }
        if (value is Delegate)
        {
            return ReferenceJson.Literal(ClosureTypes.TryGetValue(type, out var closure)
                ? $"<opaque:{closure}>"
                : throw new InvalidOperationException($"no Swift closure type for {type}; add a row to ClosureTypes"));
        }
        if (SwiftEnums.TryGetValue(type, out var swiftEnum))
        {
            return swiftEnum(value);
        }
        if (value is IDictionary dictionary)
        {
            return Dictionary(dictionary);
        }
        if (IsSet(type))
        {
            var items = ((IEnumerable)value).Cast<object?>().Select(Json).ToList();
            items.Sort((left, right) => ReferenceJson.CompareUtf8(left.CompactText, right.CompactText));
            return ReferenceJson.List(items);
        }
        if (value is IEnumerable sequence)
        {
            return ReferenceJson.List(sequence.Cast<object?>().Select(Json));
        }
        if (IsEnumCase(type))
        {
            var payload = Fields(value);
            return payload.Count == 0
                ? ReferenceJson.Literal(Label(type.Name))
                : ReferenceJson.Map(("case", ReferenceJson.Literal(Label(type.Name))), ("values", ReferenceJson.Map(payload)));
        }
        return ReferenceJson.Map(Fields(value));
    }

    /// <summary>
    /// Swift's <c>Double.description</c>: the shortest digits that round-trip, ".0" on an integral
    /// value, and an exponent (<c>e+16</c>, <c>e-05</c>) below 1e-4 or from 1e16 up.
    /// </summary>
    public static ReferenceJson SwiftDouble(double value)
    {
        if (double.IsNaN(value))
        {
            return ReferenceJson.Literal("nan");
        }
        if (double.IsInfinity(value))
        {
            return ReferenceJson.Literal(value > 0 ? "inf" : "-inf");
        }
        return ReferenceJson.Number(SwiftDescription(value));
    }

    internal static string SwiftDescription(double value)
    {
        var sign = value < 0 || (value == 0 && double.IsNegative(value)) ? "-" : "";
        if (value == 0)
        {
            return sign + "0.0";
        }
        // "R" gives the shortest round-trip digits; split them into a digit string and the
        // decimal exponent of the first digit, then lay them out by Swift's rules.
        var shortest = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        var exponentAt = shortest.IndexOf('E', StringComparison.Ordinal);
        var mantissa = exponentAt < 0 ? shortest : shortest[..exponentAt];
        var exponent = exponentAt < 0 ? 0 : int.Parse(shortest[(exponentAt + 1)..], CultureInfo.InvariantCulture);
        var point = mantissa.IndexOf('.', StringComparison.Ordinal);
        var integral = point < 0 ? mantissa : mantissa[..point];
        var fraction = point < 0 ? "" : mantissa[(point + 1)..];
        var allDigits = integral + fraction;
        var leadingZeros = allDigits.Length - allDigits.TrimStart('0').Length;
        var firstExponent = exponent + integral.Length - 1 - leadingZeros;
        var digits = allDigits.Trim('0');

        if (firstExponent < -4 || firstExponent >= 16)
        {
            var rest = digits.Length > 1 ? "." + digits[1..] : "";
            var exponentSign = firstExponent < 0 ? "-" : "+";
            var magnitude = Math.Abs(firstExponent).ToString("00", CultureInfo.InvariantCulture);
            return $"{sign}{digits[0]}{rest}e{exponentSign}{magnitude}";
        }
        if (firstExponent < 0)
        {
            return $"{sign}0.{new string('0', -firstExponent - 1)}{digits}";
        }
        var whole = digits.Length > firstExponent + 1 ? digits[..(firstExponent + 1)] : digits.PadRight(firstExponent + 1, '0');
        var after = digits.Length > firstExponent + 1 ? digits[(firstExponent + 1)..] : "0";
        return $"{sign}{whole}.{after}";
    }

    private ReferenceJson Date(DateTimeOffset date)
    {
        if (anchor is { } start)
        {
            // Swift's `rounded()` rounds halves away from zero.
            var milliseconds = Math.Round((date - start).TotalMilliseconds, MidpointRounding.AwayFromZero);
            return ReferenceJson.Number((long)milliseconds);
        }
        return ReferenceJson.Literal(date.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
    }

    private ReferenceJson Dictionary(IDictionary dictionary)
    {
        var pairs = new List<KeyValuePair<string, ReferenceJson>>();
        foreach (DictionaryEntry entry in dictionary)
        {
            var key = Json(entry.Key);
            pairs.Add(KeyValuePair.Create(key.Kind == ReferenceJson.JsonKind.Text ? key.Text : key.CompactText, Json(entry.Value)));
        }
        pairs.Sort((left, right) => ReferenceJson.CompareUtf8(left.Key, right.Key));
        return ReferenceJson.Map(pairs);
    }

    /// <summary>The stored fields of a value, base type first, in declaration order, under their Swift labels.</summary>
    private List<KeyValuePair<string, ReferenceJson>> Fields(object value)
    {
        var chain = new List<Type>();
        for (var type = value.GetType(); type is not null && type != typeof(object) && type != typeof(ValueType); type = type.BaseType)
        {
            chain.Insert(0, type);
        }
        var output = new List<KeyValuePair<string, ReferenceJson>>();
        foreach (var type in chain)
        {
            var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            foreach (var field in fields)
            {
                // A field-like event's backing field is the C# spelling of ObservableObject's
                // publisher, which Mirror does not show either.
                if (type.GetEvent(field.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null)
                {
                    continue;
                }
                var member = MemberName(field.Name);
                var label = Labels.TryGetValue((type, member), out var renamed) ? renamed : Label(member);
                output.Add(KeyValuePair.Create(label, Json(field.GetValue(value))));
            }
        }
        return output;
    }

    private static ReferenceJson SwiftCase(string name, params (string Label, ReferenceJson Value)[] payload) =>
        payload.Length == 0
            ? ReferenceJson.Literal(name)
            : ReferenceJson.Map(("case", ReferenceJson.Literal(name)), ("values", ReferenceJson.Map(payload)));

    /// <summary><c>leadIn</c>, <c>warmUp</c>, <c>set(Int)</c>, <c>rest(beforeSet:)</c>, <c>coolDown</c>, <c>block(Int)</c>.</summary>
    private static ReferenceJson SegmentKind(StrengthSessionTimeline.Kind kind)
    {
        var number = ReferenceJson.Number(kind.Number);
        return kind.Value switch
        {
            StrengthSessionTimeline.Kind.KindCase.Set => SwiftCase("set", ("_0", number)),
            StrengthSessionTimeline.Kind.KindCase.Rest => SwiftCase("rest", ("beforeSet", number)),
            StrengthSessionTimeline.Kind.KindCase.Block => SwiftCase("block", ("_0", number)),
            var other => SwiftCase(Label(other.ToString())),
        };
    }

    /// <summary><c>smooth(Double)</c> or <c>stepped(filled:)</c>.</summary>
    private static ReferenceJson PacerLevel(RepPacerLevel level) => level.IsStepped
        ? SwiftCase("stepped", ("filled", ReferenceJson.Number(level.Filled)))
        : SwiftCase("smooth", ("_0", SwiftDouble(level.Fill)));

    /// <summary><c>movement</c>, <c>strength(loaded:)</c> or <c>endRange</c>.</summary>
    private static ReferenceJson Announcement(HeadsUpAnnouncement announcement) => announcement.Kind switch
    {
        HeadsUpAnnouncement.AnnouncementKind.Strength => SwiftCase("strength", ("loaded", ReferenceJson.Flag(announcement.Loaded))),
        var other => SwiftCase(Label(other.ToString())),
    };

    /// <summary>An auto-property's backing field <c>&lt;Name&gt;k__BackingField</c> is the property <c>Name</c>.</summary>
    private static string MemberName(string fieldName)
    {
        if (fieldName.StartsWith('<'))
        {
            var end = fieldName.IndexOf('>', StringComparison.Ordinal);
            return fieldName[1..end];
        }
        return fieldName.TrimStart('_');
    }

    private static string Label(string name) =>
        name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>A sealed record nested in, and deriving from, an abstract record: one case of a Swift enum.</summary>
    private static bool IsEnumCase(Type type) =>
        type.DeclaringType is { IsAbstract: true } union && type.BaseType == union;

    private static bool IsSet(Type type) =>
        type.GetInterfaces().Any(face => face.IsGenericType &&
            (face.GetGenericTypeDefinition() == typeof(ISet<>) || face.GetGenericTypeDefinition() == typeof(IReadOnlySet<>)));
}
