using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Administration.Models.Status;
using CommonLibraries.Administration.Services.Status.Sources;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Administration.Status;

/// <summary>The lines about the company directory.</summary>
public class LoginStatusTests
{
    private static readonly DateTimeOffset noon = new(2026, 5, 1, 14, 0, 0, TimeSpan.FromHours(2));

    [TestCase(true, true, "Methods RegistrationOpen DirectoryAnswers DirectoryAsked", StatusState.Ok)]
    [TestCase(true, false, "Methods RegistrationOpen DirectoryAnswers DirectoryAsked", StatusState.Error)]
    [TestCase(true, null, "Methods RegistrationOpen", null, Description = "not asked yet")]
    [TestCase(false, null, "Methods RegistrationOpen", null)]
    public async Task The_directory_has_lines_once_it_was_asked(bool enabled, bool? answered, string names, StatusState? state)
    {
        await using var database = new AdministrationDatabase();
        await using WebApplication app = await AdministrationTestApp.StartAsync(database);
        var source = new LoginStatus(app.Services.GetRequiredService<IOptions<LoginSettings>>(),
            app.Services.GetRequiredService<IOptionsMonitor<LocalLoginSettings>>(), new AskedDirectory(enabled, answered));
        var lines = await source.GetAsync(CancellationToken.None);
        Assert.That(string.Join(" ", lines.Select(l => l.Name)), Is.EqualTo(names));
        Assert.That(lines.SingleOrDefault(l => l.Name == "DirectoryAnswers")?.State, Is.EqualTo(state));
        if (answered != null)
            Assert.That(lines.Single(l => l.Name == "DirectoryAsked").Value, Is.EqualTo("2026-05-01T12:00:00.0000000Z"));
    }

    private sealed class AskedDirectory(bool enabled, bool? answered) : IDirectoryStatus
    {
        public bool IsEnabled => enabled;

        public DirectoryContact? LastContact => answered is { } value ? new DirectoryContact(noon, value) : null;
    }
}
