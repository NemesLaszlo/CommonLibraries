using CommonLibraries.Accounts.Models.Login;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>What a provider says about itself: its addresses, and the keys that its tokens are signed with.</summary>
internal static class ProviderMetadata
{
    /// <summary>
    /// Asks the provider, unless its last answer is still good. The handler would do that too. But it asks for one person after the other,
    /// so while the provider does not answer, the last of them would wait for everybody before.
    /// </summary>
    /// <exception cref="ProviderLoginException">The provider does not answer, or not with its description.</exception>
    public static async Task LoadAsync(OpenIdConnectOptions options, CancellationToken cancelToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
        limit.CancelAfter(options.BackchannelTimeout);
        try
        {
            await options.ConfigurationManager!.GetConfigurationAsync(limit.Token).WaitAsync(limit.Token);
        }
        catch (Exception ex) when (!cancelToken.IsCancellationRequested)
        {
            var reason = ex is OperationCanceledException ? "there was no answer in time" : ex.GetBaseException().Message;
            throw new ProviderLoginException(ProviderLoginError.Unavailable, $"its description at {options.MetadataAddress} cannot be read: {reason}");
        }
    }
}
