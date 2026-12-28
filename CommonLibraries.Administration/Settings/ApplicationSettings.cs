using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Administration.Settings;

/// <summary>
/// The section <c>Administration:App</c>: how the application introduces itself. Administrators change it on the app configuration page, so
/// read it with <c>IOptionsMonitor&lt;ApplicationSettings&gt;</c>, also in a job. <c>IOptions</c> never follows a change.
/// </summary>
public class ApplicationSettings
{
    internal const string Section = ServerSettings.Section + ":App";
    internal const int NameLength = 50;
    private const int LinkLength = 300;

    /// <summary>
    /// The name that people see, at most 50 characters. Never empty when it is read: without one it is the name given to <c>AddAccounts</c>.
    /// </summary>
    [MaxLength(NameLength)]
    public string Name { get; set; } = "";

    /// <summary>The address of the privacy policy, or empty.</summary>
    [WebLink, MaxLength(LinkLength)]
    public string PrivacyUrl { get; set; } = "";

    /// <summary>The address of the terms of use, or empty.</summary>
    [WebLink, MaxLength(LinkLength)]
    public string TermsUrl { get; set; } = "";

    /// <summary>Where people get help: the address of a page or, with <c>mailto:</c>, of a mailbox. Or empty.</summary>
    [WebLink(AllowMail = true), MaxLength(LinkLength)]
    public string ContactUrl { get; set; } = "";
}
