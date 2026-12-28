using CommonLibraries.Accounts.Services.Accounts;

namespace CommonLibraries.Tests.Accounts.Login;

/// <summary>Which event cannot be written down.</summary>
public class BrokenAudit
{
    public AccountEventKind? Kind { get; set; }
}
