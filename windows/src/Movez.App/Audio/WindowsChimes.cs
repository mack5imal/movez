using System.IO;
using System.Media;
using Movez.Core.Audio;
using Movez.Core.Scheduler;

namespace Movez.App.Audio;

/// <summary>
/// The real chime player (DECISIONS 119): the port of Swift's <c>AudioChimePlayer</c>. The Mac's WAVs are
/// embedded from <c>Sources/movez/Resources/Chimes</c> (never copied) and preloaded at launch, so a
/// transition chime never arrives late. The Sounds setting is applied by the
/// <see cref="GatedChimePlayer"/> the app wraps this in, as on the Mac.
/// </summary>
/// <remarks>
/// <c>SoundPlayer</c> plays from memory without a file on disk. It plays one sound at a time for
/// the process, so a chime cuts off the one before it; the chimes are short and never meant to
/// overlap, so nothing is lost.
/// </remarks>
public sealed class WindowsChimes : IChimes, IDisposable
{
    /// <summary>Where the WAVs are embedded: <c>Chimes/&lt;name&gt;.wav</c>, the Mac bundle's own layout.</summary>
    public const string ResourceFolder = "Chimes/";

    private readonly Dictionary<Chime, SoundPlayer> players = [];

    public WindowsChimes()
    {
        Preload();
    }

    public int LoadedChimes => players.Count;

    /// <summary>The embedded name of <paramref name="chime"/>'s WAV.</summary>
    public static string ResourceName(Chime chime) => ResourceFolder + chime.ResourceName() + ".wav";

    /// <summary>The bytes of <paramref name="chime"/>'s WAV, or null when it was not embedded.</summary>
    public static byte[]? Bytes(Chime chime)
    {
        using var stream = typeof(WindowsChimes).Assembly.GetManifestResourceStream(ResourceName(chime));
        if (stream is null)
        {
            return null;
        }
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    public void Play(Chime chime)
    {
        if (!players.TryGetValue(chime, out var player))
        {
            return;
        }
        try
        {
            player.Stream?.Seek(0, SeekOrigin.Begin);
            player.Play();
        }
        catch (InvalidOperationException)
        {
            // A machine with no sound device refuses to play; a missed chime is not worth a crash.
        }
    }

    public void Dispose()
    {
        foreach (var player in players.Values)
        {
            player.Stream?.Dispose();
            player.Dispose();
        }
        players.Clear();
    }

    private void Preload()
    {
        foreach (var chime in ChimeExtensions.AllCases)
        {
            if (Bytes(chime) is not { Length: > 0 } bytes)
            {
                continue;
            }
            var player = new SoundPlayer(new MemoryStream(bytes, writable: false));
            try
            {
                player.Load();
            }
            catch (InvalidOperationException)
            {
                player.Stream?.Dispose();
                player.Dispose();
                continue;
            }
            players[chime] = player;
        }
    }
}
