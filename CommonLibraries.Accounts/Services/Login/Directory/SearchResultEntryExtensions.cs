using System.DirectoryServices.Protocols;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Reads the values of an entry. A name that the entry does not have gives nothing.</summary>
internal static class SearchResultEntryExtensions
{
    public static IReadOnlyList<string> TextsOf(this SearchResultEntry entry, string attribute) =>
        valuesOf<string>(entry, attribute).Where(isFilled).ToArray();

    public static string? TextOf(this SearchResultEntry entry, string attribute) => valuesOf<string>(entry, attribute).FirstOrDefault(isFilled);

    public static byte[]? BytesOf(this SearchResultEntry entry, string attribute) => valuesOf<byte[]>(entry, attribute).FirstOrDefault();

    private static bool isFilled(string value) => !string.IsNullOrWhiteSpace(value);

    private static IEnumerable<T> valuesOf<T>(SearchResultEntry entry, string attribute) =>
        entry.Attributes[attribute] is { } values ? values.GetValues(typeof(T)).Cast<T>() : [];
}
