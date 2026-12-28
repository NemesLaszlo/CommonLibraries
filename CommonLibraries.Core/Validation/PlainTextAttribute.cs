using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Core.Validation;

/// <summary>
/// Refuses control characters, which nobody can see. PostgreSQL stores no text with the character zero, so without this check such an input
/// ends as an error of the server. A line break in a title could add a header to an email.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class PlainTextAttribute() : ValidationAttribute("The field {0} has characters that are not allowed.")
{
    /// <summary>Allows line breaks and tabs, for a text of several lines.</summary>
    public bool AllowLines { get; init; }

    /// <inheritdoc />
    public override bool IsValid(object? value) => value is not string text || !text.Any(isRefused);

    private bool isRefused(char character)
    {
        var belongsToLines = character is '\n' or '\r' or '\t';
        return char.IsControl(character) && !(AllowLines && belongsToLines);
    }
}
