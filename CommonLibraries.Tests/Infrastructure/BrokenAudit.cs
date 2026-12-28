using CommonLibraries.Accounts.Services.Accounts;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Which event cannot be written down.</summary>
public class BrokenAudit
{
    public AccountEventKind? Kind { get; set; }
}
