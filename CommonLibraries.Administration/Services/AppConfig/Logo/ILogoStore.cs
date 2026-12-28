namespace CommonLibraries.Administration.Services.AppConfig.Logo;

/// <summary>
/// Stores the logo that an administrator uploads, where the application keeps its other files. Named with
/// <see cref="AdministrationBuilder.StoreLogoWith{TStore}"/>. All nodes have to reach the same place.
/// </summary>
public interface ILogoStore
{
    /// <summary>Stores a file.</summary>
    /// <param name="key">
    /// The name of the file: 32 digits and small letters from a to f, a dot and <c>png</c>, <c>jpg</c>, <c>webp</c> or <c>svg</c>. No key
    /// comes a second time.
    /// </param>
    /// <param name="content">The file, at most 512 KB.</param>
    /// <param name="cancelToken">Ends the call.</param>
    Task SaveAsync(string key, Stream content, CancellationToken cancelToken);

    /// <summary>Opens a file, or returns null when there is none. The caller closes it.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancelToken);

    /// <summary>Deletes a file. When there is none, nothing happens.</summary>
    Task DeleteAsync(string key, CancellationToken cancelToken);
}
