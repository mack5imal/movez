using System.Reflection;

namespace Movez.Core.App;

/// <summary>
/// The Windows counterpart of <c>MovezBundle</c>: the one place that knows where the shared
/// resources (both libraries and the health and safety notice) live. They are embedded into
/// Movez.Core from the repo root at build time, so the app and the core tests read the same bytes
/// the Mac bundles, and nothing under windows/ is a copy of them.
/// </summary>
public static class MovezResources
{
    public const string MovementLibrary = "movement-library-v4.json";
    public const string StrengthLibrary = "strength-library-v1.json";
    public const string HealthAndSafety = "HEALTH_AND_SAFETY.md";

    /// <summary>The Windows screen-capture signatures, which live under windows/ since only this app reads them.</summary>
    public const string CaptureSignatures = "capture-signatures.windows.json";

    /// <summary>The assembly that carries the resources, from any context, including tests.</summary>
    public static Assembly Assembly { get; } = typeof(MovezResources).Assembly;

    /// <summary>Opens an embedded resource by its logical name, failing loudly when it is missing.</summary>
    public static Stream Open(string name) =>
        Assembly.GetManifestResourceStream(name)
        ?? throw new FileNotFoundException($"Movez resource '{name}' is not embedded.", name);

    /// <summary>Reads an embedded resource as raw bytes, the form the JSON decoders take.</summary>
    public static byte[] ReadBytes(string name)
    {
        using var stream = Open(name);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>Reads an embedded resource as UTF-8 text.</summary>
    public static string ReadText(string name)
    {
        using var reader = new StreamReader(Open(name), System.Text.Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
