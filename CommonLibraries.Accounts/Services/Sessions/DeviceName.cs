namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>
/// Names the browser and the system of a session, such as "Chrome on Windows", so that users find a lost phone in their list. The
/// header comes from the caller: only texts of this file leave it.
/// </summary>
internal static class DeviceName
{
    /// <summary>Longer than every result, for the column.</summary>
    public const int MaxLength = 64;

    // Real headers are much shorter.
    private const int MostRead = 1000;

    // The first match counts. Most browsers also name those that they are related to: Edge says Chrome and Safari too.
    private static readonly (string Text, string Name)[] browsers =
    [
        ("Edg/", "Edge"), ("EdgA/", "Edge"), ("EdgiOS/", "Edge"),
        ("OPR/", "Opera"), ("OPT/", "Opera"),
        ("SamsungBrowser/", "Samsung Internet"),
        ("Firefox/", "Firefox"), ("FxiOS/", "Firefox"),
        ("Chrome/", "Chrome"), ("CriOS/", "Chrome"),
        ("Safari/", "Safari")
    ];

    // Android says Linux too. An iPad says that it is a Mac, unless its user asked for mobile pages.
    private static readonly (string Text, string Name)[] systems =
    [
        ("iPhone", "iPhone"), ("iPad", "iPad"), ("Android", "Android"), ("Windows", "Windows"), ("Macintosh", "macOS"), ("Linux", "Linux")
    ];

    /// <summary>The name, only the browser or the system when the other is not known, or null.</summary>
    public static string? Of(string? userAgent)
    {
        var text = userAgent is { Length: > MostRead } ? userAgent[..MostRead] : userAgent ?? "";
        var (browser, system) = (nameIn(browsers), nameIn(systems));
        return browser != null && system != null ? $"{browser} on {system}" : browser ?? system;

        string? nameIn((string Text, string Name)[] known) => known.FirstOrDefault(k => text.Contains(k.Text, StringComparison.Ordinal)).Name;
    }
}
