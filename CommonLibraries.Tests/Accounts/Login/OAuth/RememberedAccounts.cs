using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Accounts.Services.Login.OAuth;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>Remembers who got through, in place of the accounts of the application.</summary>
internal sealed class RememberedAccounts : IProviderAccountService
{
    public ProviderUser? User { get; private set; }

    public Guid? Session { get; private set; }

    public Func<ProviderLoginError?> Answer { get; set; } = () => null;

    public Task<ProviderLoginError?> SignInAsync(HttpContext context, ProviderUser user)
    {
        User = user;
        return Task.FromResult(Answer());
    }

    public Task<ProviderLoginError?> LinkAsync(HttpContext context, ProviderUser user, Guid session)
    {
        Session = session;
        return SignInAsync(context, user);
    }
}
