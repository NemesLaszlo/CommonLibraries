namespace CommonLibraries.AspNetCore.Settings;

/// <summary>The part of the section <c>HttpSettings</c> that says where the application listens. Changes need a restart.</summary>
internal sealed class HostSettings
{
    /// <summary>The name of the section.</summary>
    public const string Section = "HttpSettings";

    /// <summary>
    /// The addresses to listen on, such as <c>http://localhost:8080</c> or <c>http://+:8080</c>. Empty by default: the settings of
    /// ASP.NET Core apply.
    /// </summary>
    public string[]? Urls { get; set; }
}
