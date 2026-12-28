using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.AspNetCore.Cli;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Accounts.Cli;

internal sealed class MakeAdminHandler : CliActionHandler<MakeAdminVerb>
{
    protected override async Task Run(IServiceProvider services, MakeAdminVerb args)
    {
        if (args.UserName.ToArray() is not [var userName])
            throw new InvalidOperationException("Nothing was changed: give one user name. One with spaces needs quotation marks.");
        var made = await services.GetRequiredService<IAdministratorCommandService>()
            .MakeAdministratorAsync(userName, args.Enable, CancellationToken.None);
        if (made.WasDisabled)
            Console.WriteLine($"{made.UserName} was disabled and is enabled now.");
        Console.WriteLine(made.WasAdministrator
            ? $"{made.UserName} was an administrator already."
            : $"{made.UserName} is an administrator now. An application that is running knows it from the next request on.");
        if (made.SwitchedOff != null)
            Console.WriteLine($"The user cannot sign in with the settings as they are: {made.SwitchedOff} is off. Switch it on and start the " +
                "application again.");
    }
}
