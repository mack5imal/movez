using Movez.Core.Settings;

namespace Movez.Core.Modes;

/// <summary>What a mode request needs the caller to do next.</summary>
/// <remarks>
/// Swift's enum has one case, <c>openSetup(BreakMode)</c>: show this mode's setup. The mode has not
/// changed and will not until the setup is confirmed.
/// </remarks>
public sealed record ModeSwitchAction
{
    private ModeSwitchAction(BreakMode mode)
    {
        SetupMode = mode;
    }

    /// <summary>The mode whose setup to show.</summary>
    public BreakMode SetupMode { get; }

    public static ModeSwitchAction OpenSetup(BreakMode mode) => new(mode);

    /// <summary>
    /// Whether the action asks for the Strength first-switch sheet. Answered here so the settings
    /// window can open the right sheet without naming a mode case outside <c>Modes/</c>.
    /// </summary>
    public bool OpensStrengthSetup => SetupMode.Definition().SettingsGroup == ModeSettingsGroup.Strength;
}

/// <summary>The one way the mode changes, whether the request comes from Settings or the dropdown.</summary>
/// <remarks>
/// A mode with a set-up flag (Strength) cannot be switched to before its setup has been confirmed
/// once, because its breaks depend on answers the user has not given yet: what equipment there is,
/// how many strength breaks a day. Keeping that rule here, rather than in each control, is what
/// stops one surface from switching straight past the setup.
/// </remarks>
public static class ModeSwitch
{
    /// <summary>
    /// Switches to <paramref name="mode"/> when it is ready, or returns the setup to open when it is
    /// not. Asking for the mode already in use does nothing.
    /// </summary>
    public static ModeSwitchAction? Request(BreakMode mode, SettingsStore settings)
    {
        if (mode == settings.Mode)
        {
            return null;
        }
        if (mode.Definition().IsSetUp is { } isSetUp && !isSetUp(settings))
        {
            return ModeSwitchAction.OpenSetup(mode);
        }
        settings.Mode = mode;
        return null;
    }

    /// <summary>
    /// Saves the first-switch choices, marks Strength as set up and switches to it. No equipment is
    /// a valid answer: the user trains with bodyweight only.
    /// </summary>
    public static void ConfirmStrengthSetup(StrengthSetupChoices choices, SettingsStore settings)
    {
        settings.StrengthEquipment = new HashSet<Library.StrengthEquipment>(choices.Equipment);
        settings.StrengthSolidWallNearby = choices.SolidWallNearby;
        settings.StrengthBreaksPerDay = choices.BreaksPerDay;
        settings.StrengthDifficultyCap = choices.DifficultyCap;
        settings.StrengthSetUp = true;
        settings.Mode = BreakMode.Strength;
    }
}
