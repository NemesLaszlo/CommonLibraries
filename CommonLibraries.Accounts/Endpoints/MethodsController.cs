using CommonLibraries.Accounts.Database;
using CommonLibraries.Accounts.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Accounts.Endpoints;

/// <summary>Tells a login page what to show.</summary>
[ApiController]
[Route("api/account/methods")]
internal sealed class MethodsController(IOptions<LoginSettings> options, IAccountsDbContext db, MailLinks mail) : ControllerBase
{
    /// <summary>The ways to sign in.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<LoginMethodsDTO> Get(CancellationToken cancelToken)
    {
        var settings = options.Value;
        var local = settings.Local.Enabled;
        var setupDone = await db.AccountStates.AnyAsync(s => s.Name == AccountState.SetupDone, cancelToken);
        return new LoginMethodsDTO
        {
            Local = local,
            Directory = settings.Directory.Enabled,
            Windows = settings.Windows.Enabled,
            Providers = [.. settings.OAuthSettings.EnabledProviders.Select(p => p.Name)],
            RegistrationOpen = local && settings.Local.AllowRegistration && setupDone,
            PasswordResetByMail = local && mail.CanSendLinks(settings),
            SetupOpen = local && !setupDone
        };
    }
}
