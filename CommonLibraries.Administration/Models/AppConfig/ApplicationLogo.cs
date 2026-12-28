namespace CommonLibraries.Administration.Models.AppConfig;

/// <summary>The file of a logo. Dispose it after reading.</summary>
/// <param name="content">The file.</param>
/// <param name="contentType"><c>image/png</c>, <c>image/jpeg</c>, <c>image/webp</c> or <c>image/svg+xml</c>.</param>
public sealed class ApplicationLogo(Stream content, string contentType) : IAsyncDisposable
{
    /// <summary>The file.</summary>
    public Stream Content { get; } = content;

    /// <summary><c>image/png</c>, <c>image/jpeg</c>, <c>image/webp</c> or <c>image/svg+xml</c>. Many mail programs do not show the last one.</summary>
    public string ContentType { get; } = contentType;

    /// <inheritdoc />
    public ValueTask DisposeAsync() => Content.DisposeAsync();
}
