using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Settings;

/// <summary>
/// For a setting that pages show as a link: empty, or a complete address with <c>http:</c> or <c>https:</c>. An address such as
/// <c>javascript:</c> would run in the browser of everybody who clicks it.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class WebLinkAttribute : ValidationAttribute
{
    /// <summary>True to allow <c>mailto:</c> with an address too; false by default.</summary>
    public bool AllowMail { get; set; }

    /// <inheritdoc />
    public override bool IsValid(object? value) => value is null or "" || (value is string text && isLink(text));

    /// <inheritdoc />
    public override string FormatErrorMessage(string name) =>
        $"{name} needs a complete address that begins with http:// or https://{(AllowMail ? ", or mailto: and an email address" : "")}.";

    // Browsers ignore some characters that are not visible, so an address with one could be read in another way there.
    private bool isLink(string text) =>
        !text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) && Uri.TryCreate(text, UriKind.Absolute, out var link) && link.Scheme switch
        {
            "http" or "https" => text.StartsWith($"{link.Scheme}://", StringComparison.OrdinalIgnoreCase),
            "mailto" => AllowMail && new EmailAddressAttribute().IsValid($"{link.UserInfo}@{link.Host}"),
            _ => false
        };
}
