using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace CommonLibraries.Tests.Administration.LogFiles;

/// <summary>A folder for log files, and applications that use it.</summary>
internal sealed class LogTestFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("commonlibraries-logs-").FullName;

    /// <summary>The names of the files, in the order of the alphabet. Without those that keep the name of a server.</summary>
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

    /// <summary>An entry of <c>Serilog:WriteTo</c> as the guide has it.</summary>
    /// <param name="folder">The folder of the files.</param>
    /// <param name="others">Other arguments. Null takes one away.</param>
    public static Dictionary<string, string?> EntryOf(string folder, params (string Name, string? Value)[] others)
    {
        var args = new Dictionary<string, string?>
        {
            ["path"] = $"{folder}/TestShop-%SERVER_NAME%-.log",
            ["formatter"] = "CommonLibraries.Administration.Services.LogFiles.LogLineFormat, CommonLibraries.Administration",
            ["rollingInterval"] = "Day",
            ["rollOnFileSizeLimit"] = "true",
            ["fileSizeLimitBytes"] = "52428800",
            ["retainedFileCountLimit"] = "30",
            ["retainedFileTimeLimit"] = "14.00:00:00"
        };
        foreach (var (name, value) in others)
            args[name] = value;
        return new(args.Where(a => a.Value != null).Select(a => KeyValuePair.Create($"Serilog:WriteTo:1:Args:{a.Key}", a.Value)))
        {
            ["Serilog:WriteTo:1:Name"] = "File"
        };
    }

    /// <summary>
    /// Starts an application that logs as the libraries set it up, and writes into this folder. Without the standard logging it writes no
    /// files, but shows those that are there.
    /// </summary>
    /// <param name="database">Holds the tables.</param>
    /// <param name="settings">Settings that are added to the entry for the files, or replace a part of it.</param>
    /// <param name="server">The name of the server.</param>
    /// <param name="builder">Other registrations.</param>
    /// <param name="use">Other endpoints.</param>
    /// <param name="writes">False to leave out the standard logging.</param>
    public Task<WebApplication> StartAppAsync(AdministrationDatabase database, Dictionary<string, string?>? settings = null, string? server = null,
        Action<WebApplicationBuilder>? builder = null, Action<WebApplication>? use = null, bool writes = true)
    {
        var all = EntryOf(Path);
        foreach (var (name, value) in settings ?? [])
            all[name] = value;
        if (server != null)
            all["Administration:ServerName"] = server;
        return AdministrationTestApp.StartAsync(database, all, use: use, builder: b =>
        {
            if (writes)
                b.Common().ConfigureStandardLogging();
            builder?.Invoke(b);
        });
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
