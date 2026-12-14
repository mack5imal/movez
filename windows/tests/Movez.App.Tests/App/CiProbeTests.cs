using System.Text.Json;
using Movez.App.Debug;

namespace Movez.App.Tests.App;

/// <summary>
/// The CI probe's report. ci-wait.sh and the later window-behaviour phases read these keys, so the
/// JSON shape is pinned here; the measurements themselves are only meaningful on a real desktop and
/// are checked by reading the probe's output in the CI run.
/// </summary>
public class CiProbeTests
{
    [Fact]
    public void ReportCarriesEveryField()
    {
        var report = new CiProbeReport(
            WindowStation: "WinSta0", UserInteractive: true, SessionId: 1,
            ScreenWidth: 1024, ScreenHeight: 768, SystemDpi: 144, MonitorCount: 1,
            SetForegroundWindowReturned: true, ProbeWindowBecameForeground: true,
            ForegroundWindowClass: "HwndWrapper", NotepadPresent: true,
            NotepadPath: @"C:\Windows\System32\notepad.exe", RenderCapabilityTier: 0,
            OsVersion: "Microsoft Windows NT 10.0.26100.0", OsDescription: "Microsoft Windows 10.0.26100",
            ProcessArchitecture: "X64", Error: null);

        using var document = JsonDocument.Parse(report.ToJson());
        var root = document.RootElement;

        Assert.Equal("WinSta0", root.GetProperty("windowStation").GetString());
        Assert.True(root.GetProperty("userInteractive").GetBoolean());
        Assert.Equal(1, root.GetProperty("sessionId").GetInt32());
        var screen = root.GetProperty("primaryScreen");
        Assert.Equal(1024, screen.GetProperty("width").GetInt32());
        Assert.Equal(768, screen.GetProperty("height").GetInt32());
        Assert.Equal(144, screen.GetProperty("dpi").GetInt32());
        Assert.Equal(150, screen.GetProperty("scalePercent").GetInt32());
        Assert.Equal(1, root.GetProperty("monitorCount").GetInt32());
        var foreground = root.GetProperty("foreground");
        Assert.True(foreground.GetProperty("setForegroundWindowReturned").GetBoolean());
        Assert.True(foreground.GetProperty("probeWindowBecameForeground").GetBoolean());
        Assert.Equal("HwndWrapper", foreground.GetProperty("foregroundWindowClass").GetString());
        Assert.True(root.GetProperty("notepadPresent").GetBoolean());
        Assert.Equal(0, root.GetProperty("renderCapabilityTier").GetInt32());
        Assert.Equal("Microsoft Windows NT 10.0.26100.0", root.GetProperty("osVersion").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("error").ValueKind);
    }
}
