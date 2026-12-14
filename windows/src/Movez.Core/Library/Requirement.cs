namespace Movez.Core.Library;

/// <summary>
/// Something a movement cannot be done without. Raw values match the library's <c>requires</c> field.
/// </summary>
/// <remarks>
/// Only what is required is listed: a wall that steadies a balance pose, or "a stair or a sturdy
/// step" when a desk would do, is not. A user who says they have no wall, no floor they will use, or
/// no stairs is never served a movement that needs one.
/// </remarks>
public enum Requirement
{
    [RawValue("floor")] Floor,
    [RawValue("wall")] Wall,
    [RawValue("stairs")] Stairs,
}

public static class RequirementExtensions
{
    public static IReadOnlyList<Requirement> AllCases => RawValues.AllCases<Requirement>();

    public static string RawValue(this Requirement requirement) => RawValues.Of(requirement);

    public static string DisplayName(this Requirement requirement) => requirement.RawValue();
}
