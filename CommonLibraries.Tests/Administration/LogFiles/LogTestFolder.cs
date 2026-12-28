using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>A folder for log files, and applications that use it.</summary>
internal sealed class LogTestFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("commonlibraries-logs-").FullName;

    /// <summary>The names of the files, in the order of the alphabet. Without those with which processes take turns.</summary>
    public string[] Names => [.. new DirectoryInfo(Path).GetFiles().Select(f => f.Name).Where(n => !n.EndsWith(".lock", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    /// <summary>The text of all files. The application may still be writing them.</summary>
    public string Text => string.Concat(Names.Select(TextOf));

    public string TextOf(string name)
    {
        using var stream = new FileStream(System.IO.Path.Combine(Path, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Adds a file. Returns its path.</summary>
    public string Add(string name, string text, DateTime? modified = null)
    {
        var path = System.IO.Path.Combine(Path, name);
        File.WriteAllText(path, text);
        if (modified is { } time)
            File.SetLastWriteTimeUtc(path, time);
        return path;
    }

    /// <summary>Starts an application that logs as the libraries set it up, and writes into this folder unless another one is given.</summary>
    public Task<WebApplication> StartAppAsync(AdministrationDatabase database, Dictionary<string, string?>? settings = null, string? server = null,
        Action<WebApplicationBuilder>? builder = null, Action<WebApplication>? use = null, bool withFolder = true, bool withStandardLogging = true)
    {
        settings = new(settings ?? []);
        if (server != null)
            settings["Administration:ServerName"] = server;
        return AdministrationTestApp.StartAsync(database, settings, withFolder ? Path : null, use: use, builder: b =>
        {
            if (withStandardLogging)
                b.Common().ConfigureStandardLogging();
            builder?.Invoke(b);
        });
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
