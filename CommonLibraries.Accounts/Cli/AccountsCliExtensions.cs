using CommonLibraries.Accounts.Cli;
using CommonLibraries.AspNetCore.Cli;

namespace CommonLibraries;

/// <summary>Adds the commands of the accounts to an application.</summary>
public static class AccountsCliExtensions
{
    /// <summary>
    /// Adds the command <c>accounts</c>. <c>accounts make-admin &lt;user name&gt;</c> makes an account an administrator when nobody else
    /// can. The services of <c>AddAccounts</c> have to be registered when the command runs.
    /// </summary>
    public static ParseArgumentsOptions AddAccountsCliOptions(this ParseArgumentsOptions options) =>
        options.RegisterRootHandler(new AccountsHandler());
}
