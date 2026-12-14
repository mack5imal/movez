namespace Movez.Core.UI;

/// <summary>
/// A subscription that ends when it is disposed: the port of Combine's <c>AnyCancellable</c>,
/// which the view models keep for each publisher they follow.
/// </summary>
public sealed class Cancellable(Action cancel) : IDisposable
{
    private Action? cancel = cancel;

    public void Dispose()
    {
        cancel?.Invoke();
        cancel = null;
    }
}
