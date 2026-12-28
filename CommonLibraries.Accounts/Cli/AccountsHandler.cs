using CommonLibraries.AspNetCore.Cli;

namespace CommonLibraries.Accounts.Cli;

internal sealed class AccountsHandler : CliVerbHandler<AccountsVerb>
{
    protected override void RegisterHandlers(ParseArgumentsOptions options, IVerbCliHandlerBuilder builder) =>
        builder.RegisterHandler(new MakeAdminHandler());
}
