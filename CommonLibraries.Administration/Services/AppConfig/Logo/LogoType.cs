using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace CommonLibraries.Administration.Services.AppConfig.Logo;

/// <summary>A kind of picture that a logo can be. The key of a stored logo ends with it, so the key alone tells the content type.</summary>
internal sealed partial class LogoType
{
    private static readonly LogoType png = new("png", "image/png");
    private static readonly LogoType jpeg = new("jpg", "image/jpeg");
    private static readonly LogoType webp = new("webp", "image/webp");
    private static readonly LogoType svg = new("svg", "image/svg+xml");
    private static readonly LogoType[] all = [png, jpeg, webp, svg];

    private readonly string _ending;

    private LogoType(string ending, string contentType) => (_ending, ContentType) = (ending, contentType);

    public string ContentType { get; }

    /// <summary>The kind of a file, found in its content, because a name or a header can say anything. Null when it is none of the four.</summary>
    public static LogoType? OfContent(byte[] content)
    {
        var start = content.AsSpan();
        if (start.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]))
            return png;
        if (start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
            return jpeg;
        // Between the two words is the size of the file.
        if (start.StartsWith("RIFF"u8) && start.Length >= 12 && start[8..].StartsWith("WEBP"u8))
            return webp;
        return isSvg(content) ? svg : null;
    }

    /// <summary>The kind of a stored logo. Null when the text is not a key.</summary>
    public static LogoType? OfKey(string? key)
    {
        // Stores use a key as the name of a file, so no other text may get there.
        if (key == null || !keyForm().IsMatch(key))
            return null;
        return all.Single(type => key.EndsWith($".{type._ending}", StringComparison.Ordinal));
    }

    public string NewKey() => $"{Guid.NewGuid():N}.{_ending}";

    private static bool isSvg(byte[] content)
    {
        // Drawing programs write a DOCTYPE with short names for long addresses. The reader has to know these to understand the first element.
        // It opens no other file for them, and the limit stops names that grow into gigabytes.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 100_000 };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content), settings);
            return reader.MoveToContent() == XmlNodeType.Element && reader is { LocalName: "svg", NamespaceURI: "http://www.w3.org/2000/svg" };
        }
        catch (Exception ex) when (ex is XmlException or DecoderFallbackException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"\A[0-9a-f]{32}\.(png|jpg|webp|svg)\z")]
    private static partial Regex keyForm();
}
