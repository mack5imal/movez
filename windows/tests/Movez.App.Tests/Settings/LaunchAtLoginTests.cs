using Microsoft.Win32;
using Movez.App.Settings;
using Movez.App.Tests.Signals;

namespace Movez.App.Tests.Settings;

/// <summary>
/// Launch at login writes and removes its <c>Run</c> value under the key it is given, and nowhere
/// else (DECISIONS 117). The tests give it <c>HKCU\Software\Movez.Tests\Run</c>, and check the
/// real <c>Run</c> key, which they only read, is untouched.
/// </summary>
[Collection(TestRegistry.Collection)]
public sealed class LaunchAtLoginTests : IDisposable
{
    private const string TestRunKey = TestRegistry.Root + @"\Run";
    private const string Exe = @"C:\Program Files\Movez Test\Movez.exe";

    public LaunchAtLoginTests() => TestRegistry.DeleteAll();

    public void Dispose() => TestRegistry.DeleteAll();

    [Fact]
    public void testEnablingWritesAndDisablingRemovesTheRunValueUnderTheTestRootOnly()
    {
        var realBefore = RealRunValue();
        var service = new RegistryLaunchAtLogin(Exe, Registry.CurrentUser, TestRegistry.Guard(TestRunKey));
        Assert.False(service.IsEnabled);

        service.SetEnabled(true);
        Assert.True(service.IsEnabled);
        using (var key = Registry.CurrentUser.OpenSubKey(TestRunKey))
        {
            Assert.NotNull(key);
            Assert.Equal("\"" + Exe + "\"", key.GetValue(RegistryLaunchAtLogin.ValueName));
            Assert.Equal(RegistryValueKind.String, key.GetValueKind(RegistryLaunchAtLogin.ValueName));
        }
        Assert.Equal(realBefore, RealRunValue());

        service.SetEnabled(false);
        Assert.False(service.IsEnabled);
        using (var key = Registry.CurrentUser.OpenSubKey(TestRunKey))
        {
            Assert.Null(key?.GetValue(RegistryLaunchAtLogin.ValueName));
        }
        Assert.Equal(realBefore, RealRunValue());

        // Removing a value that is not there is not an error.
        service.SetEnabled(false);
        Assert.False(service.IsEnabled);
    }

    /// <summary>A value left by a copy of Movez that has since moved starts nothing, so it does not count as on.</summary>
    [Fact]
    public void testAValueNamingAnotherExeIsNotEnabled()
    {
        using (var key = Registry.CurrentUser.CreateSubKey(TestRegistry.Guard(TestRunKey), writable: true))
        {
            key.SetValue(RegistryLaunchAtLogin.ValueName, @"""C:\Old\Movez.exe""");
        }
        var service = new RegistryLaunchAtLogin(Exe, Registry.CurrentUser, TestRegistry.Guard(TestRunKey));
        Assert.False(service.IsEnabled);
        service.SetEnabled(true);
        Assert.True(service.IsEnabled);
    }

    /// <summary>The app's default is the real key, which this test names but never writes.</summary>
    [Fact]
    public void testTheDefaultKeyIsTheUsersRunKey()
    {
        var service = new RegistryLaunchAtLogin(Exe);
        Assert.Equal(@"Software\Microsoft\Windows\CurrentVersion\Run", service.KeyPath);
        Assert.Equal("\"" + Exe + "\"", service.Command);
    }

    private static object? RealRunValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RegistryLaunchAtLogin.RunKeyPath, writable: false);
        return key?.GetValue(RegistryLaunchAtLogin.ValueName);
    }
}
