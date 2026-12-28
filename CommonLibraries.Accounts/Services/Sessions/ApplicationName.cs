namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>The name that the application registered with.</summary>
internal sealed record ApplicationName
{
    /// <exception cref="ArgumentException">The name cannot be part of a cookie's name.</exception>
    public ApplicationName(string value)
    {
        if (string.IsNullOrEmpty(value) || !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') || value.StartsWith('_'))
            throw new ArgumentException($"The application's name '{value}' can have letters, digits, '-', '_' and '.', and does not start with '_'.");
        Value = value;
    }

    public string Value { get; }
}
