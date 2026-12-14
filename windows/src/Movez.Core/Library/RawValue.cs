using System.Reflection;

namespace Movez.Core.Library;

/// <summary>
/// The string a Swift <c>String</c>-backed enum case is written as in the JSON. Every case of a
/// ported raw-value enum carries one, so the C# member name can follow C# casing while the bytes
/// the libraries and the stores read and write stay exactly the Swift raw values.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class RawValueAttribute(string value) : Attribute
{
    public string Value { get; } = value;
}

/// <summary>
/// Swift's <c>rawValue</c>, <c>init(rawValue:)</c> and <c>allCases</c> for a C# enum whose cases
/// carry <see cref="RawValueAttribute"/>. <c>AllCases</c> is in declaration order, as Swift's
/// <c>CaseIterable</c> is, because builders that walk every case must walk them in the same order.
/// </summary>
public static class RawValues
{
    public static IReadOnlyList<TEnum> AllCases<TEnum>() where TEnum : struct, Enum => Table<TEnum>.Cases;

    /// <summary>The case's raw value, as Swift's <c>rawValue</c>.</summary>
    public static string Of<TEnum>(TEnum value) where TEnum : struct, Enum =>
        Table<TEnum>.RawByCase.TryGetValue(value, out var raw)
            ? raw
            : throw new ArgumentOutOfRangeException(nameof(value), value, $"Not a {typeof(TEnum).Name} case.");

    /// <summary>The case with this raw value, or null, as Swift's failable <c>init(rawValue:)</c>.</summary>
    public static TEnum? From<TEnum>(string raw) where TEnum : struct, Enum =>
        Table<TEnum>.CaseByRaw.TryGetValue(raw, out var value) ? value : null;

    /// <summary>Each enum's cases and raw values, read once from its attributes.</summary>
    private static class Table<TEnum> where TEnum : struct, Enum
    {
        public static readonly IReadOnlyList<TEnum> Cases;
        public static readonly Dictionary<TEnum, string> RawByCase = [];
        public static readonly Dictionary<string, TEnum> CaseByRaw = new(StringComparer.Ordinal);

        static Table()
        {
            var fields = typeof(TEnum).GetFields(BindingFlags.Public | BindingFlags.Static)
                .OrderBy(field => field.MetadataToken)
                .ToList();
            var cases = new List<TEnum>(fields.Count);
            foreach (var field in fields)
            {
                var value = (TEnum)field.GetValue(null)!;
                var raw = field.GetCustomAttribute<RawValueAttribute>()?.Value
                    ?? throw new InvalidOperationException($"{typeof(TEnum).Name}.{field.Name} has no raw value.");
                RawByCase[value] = raw;
                CaseByRaw[raw] = value;
                cases.Add(value);
            }
            Cases = cases;
        }
    }
}
