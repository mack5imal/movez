namespace Movez.Core.Library;

/// <summary>Where a movement can be performed. Raw values match <c>schema.settings</c> exactly.</summary>
public enum MovementSetting
{
    [RawValue("Any")] Any,
    [RawValue("Chair")] Chair,
    [RawValue("Desk")] Desk,
    [RawValue("Floor")] Floor,
    [RawValue("Stand")] Stand,
    [RawValue("Wall")] Wall,
}

public static class MovementSettingExtensions
{
    public static IReadOnlyList<MovementSetting> AllCases => RawValues.AllCases<MovementSetting>();

    public static string RawValue(this MovementSetting setting) => RawValues.Of(setting);

    public static string DisplayName(this MovementSetting setting) => setting.RawValue();
}
