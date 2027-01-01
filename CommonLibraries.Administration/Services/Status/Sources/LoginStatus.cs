using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Administration.Models.Status;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Administration.Services.Status.Sources;

/// <summary>How people sign in, whether they can register, and whether the company directory answers.</summary>
internal sealed class LoginStatus(IOptions<LoginSettings> login, IOptionsMonitor<LocalLoginSettings> registration, IDirectoryStatus directory)
    : IStatusSource
{
    private const string Section = "Login";

    public Task<IReadOnlyList<StatusLine>> GetAsync(CancellationToken cancelToken) => Task.FromResult<IReadOnlyList<StatusLine>>([.. lines()]);

    private IEnumerable<StatusLine> lines()
    {
        yield return StatusLine.Text(Section, "Methods", string.Join(", ", login.Value.EnabledMethods));
        // Administrators can change this while the application runs, but not the methods.
        yield return StatusLine.YesNo(Section, "RegistrationOpen", login.Value.Local.Enabled && registration.CurrentValue.AllowRegistration);

        // What this server found out when it last asked. It does not ask again for the page.
        if (!directory.IsEnabled || directory.LastContact is not { } last)
            yield break;
        yield return StatusLine.YesNo(Section, "DirectoryAnswers", last.Answered, last.Answered ? StatusState.Ok : StatusState.Error);
        yield return StatusLine.Time(Section, "DirectoryAsked", last.Time.UtcDateTime);
    }
}
