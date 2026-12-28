namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>
/// Stores the logo that an administrator uploads, where the application keeps its other files. Named with
/// <see cref="AdministrationBuilder.StoreLogoWith{TStore}"/>. All servers have to reach the same place.
/// </summary>
public interface ILogoStore
{
    /// <summary>Stores a file. A key is used once only.</summary>
    Task SaveAsync(string key, Stream content, CancellationToken cancelToken);

    /// <summary>Opens a file, or returns null when there is none.</summary>
    Task<Stream?> OpenAsync(string key, CancellationToken cancelToken);

    /// <summary>Deletes a file. When there is none, nothing happens.</summary>
    Task DeleteAsync(string key, CancellationToken cancelToken);
}
