using CommonLibraries.Accounts.Models.Login;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>A login at a provider that does not work, with the reason for the log.</summary>
internal sealed class ProviderLoginException(ProviderLoginError error, string reason) : Exception(reason)
{
    public ProviderLoginError Error => error;
}
