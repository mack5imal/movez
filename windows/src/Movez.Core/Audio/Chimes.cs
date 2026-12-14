using Movez.Core.Scheduler;

namespace Movez.Core.Audio;

/// <summary>
/// Plays the synthesised chimes, named by <see cref="Chime"/> as on the Mac; each one's file is
/// <see cref="ChimeExtensions.ResourceName"/> plus <c>.wav</c> in <c>Sources/movez/Resources/Chimes</c>.
/// The real player lives in the app, which preloads the files so a transition chime never arrives
/// late.
/// </summary>
public interface IChimes
{
    void Play(Chime chime);
}

/// <summary>
/// The Sounds setting, applied to whatever player is underneath. The gate is a wrapper rather than
/// a check inside the real player so that "sounds off means nothing is played" is a fact about the
/// app that a test can actually observe.
/// </summary>
public sealed class GatedChimePlayer : IChimes
{
    private readonly IChimes wrapped;
    private readonly Func<bool> isEnabled;

    public GatedChimePlayer(IChimes wrapping, Func<bool> isEnabled)
    {
        wrapped = wrapping;
        this.isEnabled = isEnabled;
    }

    public void Play(Chime chime)
    {
        if (!isEnabled())
        {
            return;
        }
        wrapped.Play(chime);
    }
}

/// <summary>The player the tests assert against.</summary>
public sealed class RecordingChimePlayer : IChimes
{
    private readonly List<Chime> played = [];

    public IReadOnlyList<Chime> Played => played;

    public void Play(Chime chime) => played.Add(chime);

    public int Count(Chime chime) => played.Count(each => each == chime);

    public void Clear() => played.Clear();
}
