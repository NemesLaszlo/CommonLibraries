using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>
/// The hash by which OpenSSL finds an authority in a folder: the start of the file's name. <c>openssl x509 -hash</c> prints it;
/// applications do not have to install that.
/// </summary>
internal static class CertificateNameHash
{
    public static string Of(X509Certificate2 certificate)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        var name = new AsnReader(certificate.SubjectName.RawData, AsnEncodingRules.BER).ReadSequence();
        while (name.HasData)
            writeSimplified(name.ReadSetOf(), writer);
#pragma warning disable CA5350 // OpenSSL chose SHA-1. It finds a file here and proves nothing.
        var hash = SHA1.HashData(writer.Encode());
#pragma warning restore CA5350
        return BitConverter.ToUInt32(hash).ToString("x8", CultureInfo.InvariantCulture);
    }

    private static void writeSimplified(AsnReader parts, AsnWriter writer)
    {
        using var set = writer.PushSetOf();
        while (parts.HasData)
        {
            var part = parts.ReadSequence();
            using var sequence = writer.PushSequence();
            writer.WriteObjectIdentifier(part.ReadObjectIdentifier());
            var tag = part.PeekTag();
            if (tag.TagClass == TagClass.Universal && isText((UniversalTagNumber)tag.TagValue))
                writer.WriteCharacterString(UniversalTagNumber.UTF8String, simplified(part.ReadCharacterString((UniversalTagNumber)tag.TagValue)));
            else
                writer.WriteEncodedValue(part.ReadEncodedValue().Span);
        }
    }

    private static bool isText(UniversalTagNumber type) => type is UniversalTagNumber.UTF8String or UniversalTagNumber.PrintableString
        or UniversalTagNumber.IA5String or UniversalTagNumber.T61String or UniversalTagNumber.BMPString or UniversalTagNumber.VisibleString;

    /// <summary>Without spaces around it, one space between words, and A to Z in lower case; other letters stay.</summary>
    private static string simplified(string text)
    {
        var words = text.Split((char[])[' ', '\t', '\n', '\v', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(string.Join(' ', words).Select(c => char.IsAsciiLetterUpper(c) ? char.ToLowerInvariant(c) : c));
    }
}
