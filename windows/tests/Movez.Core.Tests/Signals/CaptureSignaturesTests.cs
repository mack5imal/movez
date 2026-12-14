using System.Text;
using Movez.Core.Signals;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Signals;

/// <summary>
/// The port of <c>Tests/movezTests/CaptureSignaturesTests.swift</c>.
/// </summary>
/// <remarks>
/// The Mac's assertions about particular tools (QuickTime, ScreenFlow, Loom, the <c>screencapture</c>
/// overlay) are about the Mac's file, so they run unchanged against that file, read from its place
/// in <c>Sources/</c>: the matcher is the same code on both platforms, and it must reach the same
/// answers on the same data. The shipped Windows file has its own assertions beside them.
/// </remarks>
public sealed class CaptureSignaturesTests
{
    /// <summary>The Mac's shipped file, decoded by the port's decoder.</summary>
    private static CaptureSignatures MacSignatures => CaptureSignatures.Decode(
        File.ReadAllBytes(Path.Combine(RoutineTestSupport.RepoRoot, "Sources", "movez", "Resources", "capture-signatures.json")));

    private static CaptureSignatures WindowsSignatures => CaptureSignatures.LoadBundled();

    private static CaptureSignatures Decode(string json) => CaptureSignatures.Decode(Encoding.UTF8.GetBytes(json));

    // A bad file is loud

    /// <summary>
    /// A file that will not load turns screen-share detection off for good, so the shipped one
    /// must load, and say why when it does not. Both platforms' files load through the port's decoder.
    /// </summary>
    [Fact]
    public void testTheBundledFileLoadsWithoutError()
    {
        var windows = Record.Exception(() => CaptureSignatures.LoadBundled());
        Assert.Null(windows);
        Assert.NotNull(CaptureSignatures.Bundled());
        Assert.Null(Record.Exception(() => MacSignatures));
    }

    [Fact]
    public void testAMalformedFileThrowsRatherThanLoadingNothing()
    {
        Assert.ThrowsAny<Exception>(() => Decode("""{"note": "x", "signatures": [{"name": "No ids"}]}"""));
        Assert.ThrowsAny<Exception>(() => Decode("not json"));
    }

    /// <summary>
    /// The two flags read as optional, and are: an entry that leaves them out is an enabled
    /// signature that matches on its bundle alone, instead of a decoding error for the whole file.
    /// </summary>
    [Fact]
    public void testTheFlagsDefaultWhenLeftOut()
    {
        var decoded = Decode("""{"note": "x", "signatures": [{"name": "Tool", "bundleIds": ["a.b"], "processNames": []}]}""");
        Assert.True(decoded.Signatures[0].Enabled);
        Assert.False(decoded.Signatures[0].RequireProcessName);
        Assert.Equal("Tool", decoded.FirstMatch(["a.b"], [])?.Name);
    }

    [Fact]
    public void testTheFileLoadsWithEnoughSignatures()
    {
        var signatures = MacSignatures;
        Assert.True(signatures.Signatures.Count >= 6);
        Assert.False(string.IsNullOrEmpty(signatures.Note), "the heuristic's limitation is documented in the file");
        var names = signatures.Signatures.Select(signature => signature.Name).ToList();
        Assert.Contains(names, name => name.Contains("Zoom", StringComparison.Ordinal));
        Assert.Contains(names, name => name.Contains("Teams", StringComparison.Ordinal));
        Assert.Contains(names, name => name.Contains("OBS", StringComparison.Ordinal));
        // QuickTime has no row of its own: it records through `screencapture`, which the generic
        // row catches — see testAQuickTimeRecordingIsCaught.
        Assert.Contains(names, name => name.Contains("ScreenFlow", StringComparison.Ordinal));
        Assert.Contains(names, name => name.Contains("Loom", StringComparison.Ordinal));
    }

    /// <summary>
    /// Each enabled signature must catch something no other one does: a row whose removal changes
    /// nothing is one a maintainer will edit expecting an effect it cannot have. Checked on both files.
    /// </summary>
    [Fact]
    public void testEveryEnabledSignatureEarnsItsPlace()
    {
        foreach (var file in new[] { MacSignatures, WindowsSignatures })
        {
            var all = file.Signatures;
            for (var index = 0; index < all.Count; index++)
            {
                var signature = all[index];
                if (!signature.Enabled)
                {
                    continue;
                }
                var others = all.Where((_, other) => other != index).ToList();
                var without = new CaptureSignatures("", others);
                Assert.True(
                    without.FirstMatch(signature.BundleIds, signature.ProcessNames) is null,
                    $"{signature.Name} is already covered by another signature");
            }
        }
    }

    /// <summary>QuickTime records through <c>screencapture</c>, which the generic row catches.</summary>
    [Fact]
    public void testAQuickTimeRecordingIsCaught()
    {
        var signatures = MacSignatures;
        Assert.Equal("macOS screen recording", signatures.FirstMatch(["com.apple.QuickTimePlayerX"], ["screencapture"])?.Name);
        Assert.Null(signatures.FirstMatch(["com.apple.QuickTimePlayerX"], []));
    }

    [Fact]
    public void testZoomOnlyMatchesWithItsShareHelper()
    {
        var signatures = MacSignatures;
        Assert.Null(signatures.FirstMatch(["us.zoom.xos"], ["zoom.us"]));
        Assert.Equal("Zoom screen share", signatures.FirstMatch(["us.zoom.xos"], ["CptHost"])?.Name);

        // The same rule in the Windows file, where the running list is both sets.
        var windows = WindowsSignatures;
        string[] zoomAlone = ["Zoom.exe", "explorer.exe"];
        string[] sharing = ["Zoom.exe", "CptHost.exe"];
        Assert.Null(windows.FirstMatch(zoomAlone, zoomAlone));
        Assert.Equal("Zoom screen share", windows.FirstMatch(sharing, sharing)?.Name);
        string[] shouting = ["ZOOM.EXE", "cpthost.EXE"];
        Assert.Equal("Zoom screen share", windows.FirstMatch(shouting, shouting)?.Name);
    }

    [Fact]
    public void testAToolThatRunsAllDayDoesNotSuppressOnItsOwn()
    {
        // Verified on a real machine: Loom sits in the background with its recorder helper already
        // running, so its presence says nothing about whether a recording is live.
        var signatures = MacSignatures;
        Assert.Null(signatures.FirstMatch(["com.loom.desktop"], ["loom-recorder-production"]));
        var loom = signatures.Signatures.FirstOrDefault(signature => signature.Name == "Loom");
        Assert.False(loom?.Enabled);
        Assert.NotNull(loom?.DisabledReason);

        // On Windows, Teams and Snipping Tool stay listed but off until confirmed on a real PC.
        var windows = WindowsSignatures;
        foreach (var name in new[] { "Microsoft Teams screen share", "Snipping Tool recording" })
        {
            var signature = windows.Signatures.FirstOrDefault(candidate => candidate.Name == name);
            Assert.NotNull(signature);
            Assert.False(signature.Enabled);
            Assert.False(string.IsNullOrEmpty(signature.DisabledReason));
        }
        string[] running = ["ms-teams.exe", "SnippingTool.exe"];
        Assert.Null(windows.FirstMatch(running, running));
    }

    [Fact]
    public void testAlwaysOnRecordersMatchOnPresence()
    {
        var signatures = MacSignatures;
        Assert.Equal("OBS Studio", signatures.FirstMatch(["com.obsproject.obs-studio"], [])?.Name);
        Assert.Equal("macOS screen recording", signatures.FirstMatch([], ["screencapture"])?.Name);
        Assert.Null(signatures.FirstMatch(["com.apple.Safari"], ["Safari"]));

        var windows = WindowsSignatures;
        string[] obs = ["obs64.exe"];
        Assert.Equal("OBS Studio", windows.FirstMatch(obs, obs)?.Name);
        string[] browsing = ["msedge.exe", "explorer.exe"];
        Assert.Null(windows.FirstMatch(browsing, browsing));
    }

    [Fact]
    public void testOnlyATruncatedNameIsAllowedToMatchOnAPrefix()
    {
        Assert.True(CaptureSignature.NamesMatch("CptHost", "CptHost"));
        Assert.False(CaptureSignature.NamesMatch("Finder", "CptHost"));

        // A name that filled proc_name's buffer is clipped, and matches what it is a prefix of.
        var clipped = new string('a', CaptureSignature.NameLimit);
        Assert.True(CaptureSignature.NamesMatch(clipped, clipped + " (Screen Share)"));
        Assert.False(CaptureSignature.NamesMatch(clipped[..^1], clipped + " (Screen Share)"));
    }

    /// <summary>
    /// The overlay ⌘⇧5 leaves running is called <c>screencaptureui</c>. Matching it against the
    /// <c>screencapture</c> signature suppressed every break for as long as it lingered.
    /// </summary>
    [Fact]
    public void testTheScreenshotOverlayDoesNotCountAsARecording()
    {
        var signatures = MacSignatures;
        Assert.False(CaptureSignature.NamesMatch("screencaptureui", "screencapture"));
        Assert.Null(signatures.FirstMatch([], ["screencaptureui"]));
        Assert.Equal("macOS screen recording", signatures.FirstMatch([], ["screencapture"])?.Name);
    }

    /// <summary>
    /// The real monitor reads the shipped Windows file: four signatures, two enabled (the Mac's has
    /// eight and five). The process table is readable on the Mac as on Windows.
    /// </summary>
    [Fact]
    public void testTheRealMonitorReadsTheBundledFile()
    {
        var monitor = new ScreenCaptureMonitor();
        Assert.True(monitor.SignatureCount >= 4);
        Assert.True(monitor.EnabledSignatureCount >= 2);
        Assert.NotEmpty(ScreenCaptureMonitor.RunningProcessNames());
    }

    [Fact]
    public void testAnInjectedProcessListDrivesTheMonitor()
    {
        var monitor = new ScreenCaptureMonitor(
            new CaptureSignatures("test", [new CaptureSignature("Fake recorder", [], ["fake-recorder"], requireProcessName: false)]),
            () => new HashSet<string>(["fake-recorder"]));
        Assert.True(monitor.IsCaptured());
        Assert.Equal("Fake recorder", monitor.MatchedSignature()?.Name);
    }
}
