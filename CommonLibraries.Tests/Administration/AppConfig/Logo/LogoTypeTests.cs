using System.Text;
using CommonLibraries.Administration.Services.AppConfig.Logo;

namespace CommonLibraries.Tests.Administration.AppConfig.Logo;

/// <summary>Which files can be a logo.</summary>
public class LogoTypeTests
{
    internal const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><circle r=\"5\"/></svg>";

    internal static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    internal static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    internal static readonly byte[] WebP = [.. "RIFF"u8, 9, 0, 0, 0, .. "WEBPVP8 "u8];

    [Test]
    public void Pictures_are_found_by_their_first_bytes() =>
        Assert.That(new[] { Png, Jpeg, WebP }.Select(typeOf), Is.EqualTo(["image/png", "image/jpeg", "image/webp"]));

    [TestCase(Svg)]
    [TestCase("\uFEFF<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- drawn by hand -->\n" + Svg)]
    [TestCase("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">" + Svg)]
    [TestCase("<!DOCTYPE svg [<!ENTITY ns_svg \"http://www.w3.org/2000/svg\"><!ENTITY ns_x \"http://example.com/x\">]>" +
        "<svg xmlns=\"&ns_svg;\" xmlns:x=\"&ns_x;\"/>")]
    [TestCase("<s:svg xmlns:s=\"http://www.w3.org/2000/svg\"/>")]
    public void An_SVG_is_found_by_its_first_element(string text) => Assert.That(typeOf(Encoding.UTF8.GetBytes(text)), Is.EqualTo("image/svg+xml"));

    [Test]
    public void An_SVG_can_have_another_encoding() =>
        Assert.That(typeOf([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Svg)]), Is.EqualTo("image/svg+xml"));

    [TestCase("")]
    [TestCase("just a text")]
    [TestCase("PNG")]
    [TestCase("GIF89a")]
    [TestCase("RIFF1234WAVE")]
    [TestCase("RIFF")]
    [TestCase("<svg/>")]
    [TestCase("<html xmlns=\"http://www.w3.org/1999/xhtml\"><svg xmlns=\"http://www.w3.org/2000/svg\"/></html>")]
    [TestCase("<?xml version=\"1.0\" encoding=\"no-such-thing\"?>" + Svg)]
    [TestCase("<!DOCTYPE svg [<!ENTITY a SYSTEM \"file:///etc/hostname\">]><svg xmlns=\"http://www.w3.org/2000/svg\" id=\"&a;\"/>")]
    public void Everything_else_is_none(string text) => Assert.That(typeOf(Encoding.UTF8.GetBytes(text)), Is.Null);

    [Test]
    public void Bytes_that_are_no_text_are_none() => Assert.That(typeOf([0x3C, 0xC3, 0x28, 0xFF, 0xFE, 0x00]), Is.Null);

    [Test, CancelAfter(10_000)]
    public void Names_that_grow_without_end_are_refused()
    {
        var text = new StringBuilder("<!DOCTYPE svg [<!ENTITY a0 \"aaaaaaaaaa\">");
        for (var i = 1; i < 12; i++)
            text.Append($"<!ENTITY a{i} \"{string.Concat(Enumerable.Repeat($"&a{i - 1};", 10))}\">");
        text.Append("]><svg xmlns=\"http://www.w3.org/2000/svg\" id=\"&a11;\"/>");
        Assert.That(typeOf(Encoding.UTF8.GetBytes(text.ToString())), Is.Null);
    }

    [Test]
    public void A_key_has_the_kind_of_its_picture() =>
        Assert.That(new[] { Png, Jpeg, WebP }.Select(p => LogoType.OfKey(LogoType.OfContent(p)!.NewKey())!.ContentType),
            Is.EqualTo(["image/png", "image/jpeg", "image/webp"]));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("logo.png")]
    [TestCase("0123456789abcdef0123456789abcdef")]
    [TestCase("0123456789abcdef0123456789abcdef.gif")]
    [TestCase("0123456789ABCDEF0123456789abcdef.png")]
    [TestCase("0123456789abcdef0123456789abcdef.png\n")]
    [TestCase("../0123456789abcdef0123456789abcdef.png")]
    public void Another_text_is_not_a_key(string? key) => Assert.That(LogoType.OfKey(key), Is.Null);

    private static string? typeOf(byte[] content) => LogoType.OfContent(content)?.ContentType;
}
