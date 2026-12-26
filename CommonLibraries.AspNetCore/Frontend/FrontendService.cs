using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace CommonLibraries.AspNetCore.Frontend;

/// <summary>Serves built frontends, using the compressed files that the build left next to the originals (.br, .gz, .zstd).</summary>
internal sealed class FrontendService(IWebHostEnvironment environment, IOptions<FrontendSettings> options, ILogger<FrontendService> log)
{
    private const string EntryDocument = "index.html";

    private static readonly (string Extension, string Encoding)[] compressions = [(".br", "br"), (".gz", "gzip"), (".zstd", "zstd")];

    private readonly Dictionary<string, FrontendFile> _files = [];
    private readonly HashSet<string> _prefixes = [];

    public void Initialize()
    {
        var settings = options.Value;
        add("", settings);
        foreach (var extra in settings.ExtraFrontendSettings ?? [])
            add($"/{extra.UrlPrefix.Trim('/')}", extra);
        log.LogInformation("{Count} frontend files found", _files.Count);
    }

    public async Task ServeAsync(HttpContext context, RequestDelegate next)
    {
        var path = context.Request.Path.Value ?? "";
        if (!isRead(context.Request))
            await next(context);
        else if (_files.TryGetValue(path, out var file))
            await sendAsync(context, file, next);
        else if (_prefixes.Contains(path) && withSlash(context.Request) is var target && RedirectHttpResult.IsLocalUrl(target))
            context.Response.Redirect(target);
        else
            await next(context);
    }

    // Without the slash, the browser would look for the files of this page next to it, at the root. The base path can come from
    // the header X-Forwarded-Prefix, so the caller checks that the result stays on this site.
    private static string withSlash(HttpRequest request) => $"{request.PathBase}{request.Path}/{request.QueryString}";

    /// <summary>Answers a route inside a frontend with the page of that frontend.</summary>
    public Task ServePageAsync(HttpContext context)
    {
        var prefix = _prefixes.Where(p => context.Request.Path.StartsWithSegments(p, StringComparison.Ordinal)).MaxBy(p => p.Length);
        if (isRead(context.Request) && _files.TryGetValue($"{prefix}/", out var page))
            return sendAsync(context, page, notFound);
        return notFound(context);

        static Task notFound(HttpContext context)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }
    }

    private static bool isRead(HttpRequest request) => HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);

    private async Task sendAsync(HttpContext context, FrontendFile file, RequestDelegate otherwise)
    {
        var request = context.Request;
        var accepted = request.GetTypedHeaders().AcceptEncoding;
        var variant = file.Variants.First(v => v.Encoding == null
            || accepted.Any(a => a.Value.Equals(v.Encoding, StringComparison.OrdinalIgnoreCase) && a.Quality != 0));
        FileStream content;
        try
        {
            content = new FileStream(variant.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        }
        catch (IOException ex)
        {
            log.LogError(ex, "The frontend file {Path} could not be read", variant.Path);
            await otherwise(context);
            return;
        }
        await using (content)
        {
            var response = context.Response;
            response.ContentType = file.MimeType;
            response.GetTypedHeaders().LastModified = file.LastModified;
            if (file.Variants.Length > 1)
                response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptEncoding);
            if (variant.Encoding != null)
                response.Headers.ContentEncoding = variant.Encoding;
            if (file.CacheControl != null)
                response.Headers.CacheControl = file.CacheControl;
            // Not "or later": after a return to an older version, the browser has the later file.
            if (request.GetTypedHeaders().IfModifiedSince == file.LastModified)
            {
                response.StatusCode = StatusCodes.Status304NotModified;
                return;
            }
            response.ContentLength = content.Length;
            if (HttpMethods.IsGet(request.Method))
                await content.CopyToAsync(response.Body, context.RequestAborted);
        }
    }

    private void add(string prefix, FrontendSettingsBase settings)
    {
        // Never the folder of the application instead: it holds the settings, with their secrets.
        if (string.IsNullOrEmpty(environment.WebRootPath))
            throw new DirectoryNotFoundException($"The application has no wwwroot folder, so there is no frontend to serve: {environment.ContentRootPath}");
        var root = new DirectoryInfo(Path.Combine(environment.WebRootPath, settings.RootFolder));
        if (!root.Exists)
            throw new DirectoryNotFoundException($"The frontend folder does not exist: {root.FullName}");
        if (prefix.Length > 0)
            _prefixes.Add(prefix);
        var contentTypes = new FileExtensionContentTypeProvider();
        foreach (var file in root.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (compressions.Any(c => file.Name.EndsWith(c.Extension, StringComparison.OrdinalIgnoreCase)))
                continue;
            var relativePath = Path.GetRelativePath(root.FullName, file.FullName).Replace('\\', '/');
            var isEntry = relativePath.Equals(EntryDocument, StringComparison.OrdinalIgnoreCase);
            var info = new FrontendFile(
                contentTypes.TryGetContentType(file.Name, out var mimeType) ? mimeType : "application/octet-stream",
                // Whole seconds, as the header holds them.
                DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeSeconds()),
                cacheControl(settings.CacheFor, isEntry),
                variantsOf(file));
            _files[$"{prefix}/{relativePath}"] = info;
            if (isEntry)
                _files[$"{prefix}/"] = info;
        }
    }

    // The smallest first; the original is always the last, because everyone accepts it.
    private static FileVariant[] variantsOf(FileInfo file) =>
    [
        .. compressions
            .Select(c => (File: new FileInfo(file.FullName + c.Extension), c.Encoding))
            .Where(c => c.File.Exists)
            .OrderBy(c => c.File.Length)
            .Select(c => new FileVariant(c.File.FullName, c.Encoding)),
        new FileVariant(file.FullName, null)
    ];

    // A build gives its files new names, so they can be kept; index.html keeps its name and points at them.
    private static string? cacheControl(TimeSpan? cacheFor, bool isEntry) => (cacheFor, isEntry) switch
    {
        (_, true) => "no-cache",
        (null, _) => null,
        ({ } time, _) => string.Create(CultureInfo.InvariantCulture, $"public,max-age={(long)time.TotalSeconds}")
    };

    private sealed record FrontendFile(string MimeType, DateTimeOffset LastModified, string? CacheControl, FileVariant[] Variants);

    private sealed record FileVariant(string Path, string? Encoding);
}
