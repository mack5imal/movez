namespace Movez.Core.UI.Overlay;

/// <summary>What a key does while a break is on screen. The port of Swift's <c>OverlayKeyAction</c>.</summary>
public enum OverlayKeyAction
{
    /// <summary>A movement break's → and Return: the next block.</summary>
    Next,

    /// <summary>A movement break's Space: pause or resume.</summary>
    TogglePause,

    /// <summary>A strength or end-range break's Space, → and Return: the disc.</summary>
    Disc,

    /// <summary>Anything else, Escape included: the overlay swallows it and nothing happens.</summary>
    Ignored,
}

/// <summary>
/// The overlay's keys, as Windows virtual-key codes. The port of Swift's <c>OverlayKeyMap</c>,
/// which reads macOS key codes; the mapping from key to action is the same.
/// </summary>
/// <remarks>
/// The Mac lists Return and the keypad's Enter separately because macOS gives them different
/// codes. Windows reports both as <c>VK_RETURN</c>, so one constant covers the two.
/// </remarks>
public static class OverlayKeyMap
{
    public const int Space = 0x20;
    public const int RightArrow = 0x27;
    public const int ReturnKey = 0x0D;

    /// <summary>A movement break: → and Return go on, Space pauses.</summary>
    public static OverlayKeyAction Routine(int keyCode) => keyCode switch
    {
        RightArrow or ReturnKey => OverlayKeyAction.Next,
        Space => OverlayKeyAction.TogglePause,
        _ => OverlayKeyAction.Ignored,
    };

    /// <summary>A strength or end-range break: every advancing key is the disc, so Space never pauses.</summary>
    public static OverlayKeyAction Timeline(int keyCode) => keyCode switch
    {
        Space or RightArrow or ReturnKey => OverlayKeyAction.Disc,
        _ => OverlayKeyAction.Ignored,
    };
}
