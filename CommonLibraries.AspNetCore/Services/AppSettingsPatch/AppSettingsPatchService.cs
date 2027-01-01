using System.Globalization;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.AspNetCore.Services.AppSettingsPatch;

internal sealed class AppSettingsPatchService : IAppSettingsPatchService
{
    private readonly List<(LogLevel Level, Exception? Exception, string Message)> _entries = [];

    public void LogEntries(ILogger log)
    {
        foreach (var (level, exception, message) in _entries)
            log.Log(level, exception, "{Message}", message);
    }

    /// <summary>Brings the settings file up to date. Never throws: the application can start with the settings it has.</summary>
    /// <returns>
    /// Whether the configuration can read the content from the file now; the content is null when the file stays in use as it is.
    /// </returns>
    public (bool Saved, string? Content) Patch(string folder, PatchAppSettingsConfig config)
    {
        var path = Path.Combine(folder, config.SettingsFile);
        var templatePath = Path.Combine(folder, config.TemplateFile);
        // Usual during development, where the project has only the settings.
        if (!File.Exists(templatePath))
        {
            add(LogLevel.Information, null, $"{config.SettingsFile} was not updated, because there is no {config.TemplateFile}");
            return (false, readHidden(path));
        }

        string original, patched;
        try
        {
            original = File.ReadAllText(path);
            patched = createContent(original, File.ReadAllText(templatePath), config.RemoveUnknownSettings);
        }
        catch (Exception ex)
        {
            add(LogLevel.Error, ex, $"{config.SettingsFile} was not updated: the new content could not be put together");
            return (false, readHidden(path));
        }
        if (original == patched)
        {
            add(LogLevel.Information, null, $"{config.SettingsFile} is up to date");
            return (!isHidden(path), patched);
        }

        var backupPath = $"{path}.backup.{DateTime.UtcNow.ToString("yyyy-MM-dd_HH_mm_ss", CultureInfo.InvariantCulture)}";
        try
        {
            File.Copy(path, backupPath, overwrite: true);
            flush(backupPath);
            if (!overwriteFile(path, original, patched, backupPath))
            {
                add(LogLevel.Information, null, $"{config.SettingsFile} was changed during the start. This run uses the values from " +
                    "before the change; the next start reads and updates the file");
                return (false, patched);
            }
        }
        catch (Exception ex) when (isReadOnly(ex, path))
        {
            add(LogLevel.Information, null, $"{config.SettingsFile} is read-only. New settings have their defaults until the file is updated");
            return (false, patched);
        }
        catch (Exception ex)
        {
            add(LogLevel.Warning, ex, $"{config.SettingsFile} was not updated: it could not be written");
            return (false, patched);
        }
        add(LogLevel.Information, null, $"{config.SettingsFile} was updated with new settings");
        return (true, patched);
    }

    /// <summary>The settings in <paramref name="json"/>, in a form that configuration sources can hold.</summary>
    public static Dictionary<string, string?> ReadSettings(string json) =>
        new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build()
            .AsEnumerable().Where(s => s.Value != null).ToDictionary(s => s.Key, s => s.Value);

    private static string createContent(string original, string template, bool removeUnknown)
    {
        var newLine = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var patched = JsonDocumentWithComments.Parse(template)
            .WithValuesOf(JsonDocumentWithComments.Parse(original), !removeUnknown)
            .Write(newLine);
        if (original.EndsWith('\n'))
            patched += newLine;
        // Fails when ASP.NET Core could not start with it, for example because a setting is there twice, once as "A:B".
        _ = ReadSettings(patched);
        return patched;
    }

    // The copy may still be only in the memory of the operating system, where a power cut would lose it.
    private static void flush(string path)
    {
        try
        {
            using var file = File.OpenHandle(path, access: FileAccess.Write);
            RandomAccess.FlushToDisk(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The copy exists, a virus scanner may have it open: no reason to skip the update.
        }
    }

    // Writes in place, so the owner, rights, links and mounts of the file stay as they are. File.WriteAllText is not used
    // because it empties the file first: when the write then fails, for example on a full disk, the settings are lost.
    // Returns false when the file has changed since it was read.
    private bool overwriteFile(string path, string original, string patched, string backupPath)
    {
        if (isHidden(path))
            throw new UnauthorizedAccessException($"{path} is a hidden or system file.");
        var newBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetBytes(patched);
        // No buffer: a failed write leaves nothing in the stream that could be written later, over the restored old text.
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, bufferSize: 0, FileOptions.None);
        var oldBytes = new byte[file.Length];
        // A file that got shorter meanwhile leaves zeros at the end here, so it counts as changed below.
        file.ReadAtLeast(oldBytes, oldBytes.Length, throwOnEndOfStream: false);
        // Decodes like the File.ReadAllText that read the original content.
        using var oldTextReader = new StreamReader(new MemoryStream(oldBytes));
        if (oldTextReader.ReadToEnd() != original)
            return false;
        try
        {
            write(newBytes);
            return true;
        }
        catch
        {
            // The write may have replaced a part of the old text already, so the application could not start with the file.
            try
            {
                write(oldBytes);
            }
            catch (Exception ex)
            {
                add(LogLevel.Error, ex, $"The previous content of {path} could not be restored. Copy it back from {backupPath} before the next start");
            }
            throw;
        }

        void write(byte[] bytes)
        {
            file.Position = 0;
            file.Write(bytes);
            file.SetLength(bytes.Length);
            file.Flush(true);
        }
    }

    // The configuration does not read hidden and system files, so the caller has to use the values from memory.
    private static bool isHidden(string path) =>
        (File.GetAttributes(path) & (FileAttributes.Hidden | FileAttributes.System)) != 0;

    // Null when the configuration reads the file itself, or when the application could not start with its text.
    private static string? readHidden(string path)
    {
        try
        {
            if (!isHidden(path))
                return null;
            var content = File.ReadAllText(path);
            _ = ReadSettings(content);
            return content;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool isReadOnly(Exception ex, string path)
    {
        if (ex is UnauthorizedAccessException)
            return true;
        if (ex is not IOException)
            return false;
        // EROFS (Linux, macOS), ERROR_WRITE_PROTECT (Windows)
        if (ex.HResult is 30 or unchecked((int)0x80070013))
            return true;
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void add(LogLevel level, Exception? exception, string message) => _entries.Add((level, exception, message));
}
