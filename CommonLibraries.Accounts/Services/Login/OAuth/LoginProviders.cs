using CommonLibraries.Accounts.Settings;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Services.Login.OAuth;

/// <summary>The providers that are switched on.</summary>
internal sealed class LoginProviders(IOptions<LoginSettings> settings)
{
    public IReadOnlyList<LoginProvider> Enabled { get; } =
        [.. settings.Value.OAuthSettings.EnabledProviders.Select(p => create(p.Name, p.Setting, p.Settings))];

    /// <summary>The provider with a name as it is in addresses, or null when it is not on.</summary>
    public LoginProvider? Find(string? name) => Enabled.FirstOrDefault(p => p.Name == name);

    private static LoginProvider create(string name, string setting, ProviderLoginSettings settings) => settings switch
    {
        MicrosoftLoginSettings microsoft => new MicrosoftProvider(name, setting, microsoft),
        OktaLoginSettings okta => new OktaProvider(name, setting, okta),
        _ => new GoogleProvider(name, setting, settings)
    };
}
