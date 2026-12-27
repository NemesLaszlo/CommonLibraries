using CommonLibraries.Accounts.Mail;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Accounts.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>Tells a login page what to show.</summary>
[ApiController]
[Route("api/account/methods")]
internal sealed class MethodsController(IOptions<LoginSettings> options, IOptionsMonitor<LocalLoginSettings> registration, AccountCreation creation,
    AccountMails mails) : ControllerBase
{
    /// <summary>The ways to sign in.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<LoginMethodsDTO> Get(CancellationToken cancelToken)
    {
        var settings = options.Value;
        var local = settings.Local.Enabled;
        var setupDone = await creation.IsSetupDoneAsync(cancelToken);
        return new LoginMethodsDTO
        {
            Local = local,
            Directory = settings.Directory.Enabled,
            Windows = settings.Windows.Enabled,
            Providers = [.. settings.OAuthSettings.EnabledProviders.Select(p => p.Name)],
            RegistrationOpen = local && registration.CurrentValue.AllowRegistration && setupDone,
            PasswordResetByMail = local && mails.CanSendLinks,
            SetupOpen = local && !setupDone
        };
    }
}
