namespace Movez.Core.Library;

/// <summary>The seven movement families in the library. Raw values are the id prefixes used in the JSON.</summary>
public enum Bucket
{
    [RawValue("FLX")] Flx,
    [RawValue("CIR")] Cir,
    [RawValue("STR")] Str,
    [RawValue("BAL")] Bal,
    [RawValue("HWF")] Hwf,
    [RawValue("EYE")] Eye,
    [RawValue("BRE")] Bre,
}

public static class BucketExtensions
{
    public static IReadOnlyList<Bucket> AllCases => RawValues.AllCases<Bucket>();

    public static string RawValue(this Bucket bucket) => RawValues.Of(bucket);

    public static string DisplayName(this Bucket bucket) => bucket switch
    {
        Bucket.Flx => "Flexibility & mobility",
        Bucket.Cir => "Circulation & metabolic",
        Bucket.Str => "Strength",
        Bucket.Bal => "Balance & proprioception",
        Bucket.Hwf => "Hands, wrists & forearms",
        Bucket.Eye => "Eyes",
        Bucket.Bre => "Breath & posture",
        _ => throw new ArgumentOutOfRangeException(nameof(bucket), bucket, null),
    };
}
