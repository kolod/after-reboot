namespace AfterReboot.Core.Events;

/// <summary>
/// A Windows event log record reduced to what the analysis needs. <see cref="Data"/> holds named
/// <c>EventData</c>/<c>UserData</c> values; <see cref="Values"/> keeps them in order for events whose data is unnamed.
/// </summary>
public sealed record LogEvent(
    string LogName,
    string Provider,
    int Id,
    DateTime TimeUtc,
    int Level,
    IReadOnlyDictionary<string, string> Data,
    IReadOnlyList<string> Values,
    string? BinaryHex = null,
    string? Message = null)
{
    public string? Get(string name) => Data.TryGetValue(name, out var value) ? value : null;

    public string? At(int index) => index >= 0 && index < Values.Count ? Values[index] : null;

    /// <summary>Named value with a positional fallback (User32 1074 uses <c>param1</c>…<c>param7</c>).</summary>
    public string? GetOrAt(string name, int index) => Get(name) ?? At(index);

    public bool Is(string provider, int id) =>
        Id == id && string.Equals(Provider, provider, StringComparison.OrdinalIgnoreCase);

    public bool IsFrom(string provider) => string.Equals(Provider, provider, StringComparison.OrdinalIgnoreCase);
}
