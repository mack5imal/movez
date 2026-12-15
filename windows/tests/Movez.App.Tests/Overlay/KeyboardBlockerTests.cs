using Movez.App.Overlay;

namespace Movez.App.Tests.Overlay;

/// <summary>
/// The keys the overlay's keyboard hook must never swallow, so the Start menu and Task Manager stay
/// reachable while a break is up (DECISIONS 113).
/// </summary>
public class KeyboardBlockerTests
{
    [Theory]
    [InlineData(0x5Bu)]
    [InlineData(0x5Cu)]
    [InlineData(0x10u)]
    [InlineData(0x11u)]
    [InlineData(0xA0u)]
    [InlineData(0xA1u)]
    [InlineData(0xA2u)]
    [InlineData(0xA3u)]
    public void WindowsKeysAndCtrlShiftAlwaysPass(uint virtualKey)
    {
        Assert.True(KeyboardBlocker.AlwaysPasses(virtualKey));
    }

    [Theory]
    [InlineData(0x41u)]
    [InlineData(0x1Bu)]
    [InlineData(0x0Du)]
    [InlineData(0x20u)]
    [InlineData(0x27u)]
    public void TypingKeysDoNotAlwaysPass(uint virtualKey)
    {
        Assert.False(KeyboardBlocker.AlwaysPasses(virtualKey));
    }
}
