using System.Collections.Concurrent;
using CommonLibraries.Administration.Services.AppConfig.Logo;

namespace CommonLibraries.Tests.Administration.AppConfig.Logo;

/// <summary>The files that all nodes of a test share.</summary>
internal sealed class TestLogoFiles
{
    public ConcurrentDictionary<string, byte[]> Files { get; } = new();

    public bool FailsToSave { get; set; }

    public bool FailsToDelete { get; set; }
}

internal sealed class TestLogoStore(TestLogoFiles files) : ILogoStore
{
    public async Task SaveAsync(string key, Stream content, CancellationToken cancelToken)
    {
        if (files.FailsToSave)
            throw new IOException("The share is away");
        var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancelToken);
        Assert.That(files.Files.TryAdd(key, copy.ToArray()), Is.True, "a key is used once");
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken cancelToken) =>
        Task.FromResult<Stream?>(files.Files.TryGetValue(key, out var content) ? new MemoryStream(content) : null);

    public Task DeleteAsync(string key, CancellationToken cancelToken)
    {
        if (files.FailsToDelete)
            throw new IOException("The file is open");
        files.Files.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
