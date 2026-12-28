using CommandLine;

namespace CommonLibraries.Accounts.Cli;

[Verb("make-admin", HelpText = "Makes an account an administrator. The application may run meanwhile")]
internal sealed class MakeAdminVerb
{
    // Several, because the parser would leave out what is too much, and the first word of a name can be the name of another account.
    [Value(0, MetaName = "user name", Required = true, HelpText = "The user name of an account that exists. One with spaces needs quotation marks")]
    public IEnumerable<string> UserName { get; set; } = [];

    [Option("enable", HelpText = "Enables the account too, when it is disabled")]
    public bool Enable { get; set; }
}
