using CommonLibraries.Accounts;
using CommonLibraries.Accounts.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.DirectoryLogin;

/// <summary>What the status says without a directory. <see cref="DirectoryLiveTests"/> has the answers of real ones.</summary>
public class DirectoryStatusTests
{
    [Test]
    public async Task An_application_without_a_directory_can_read_the_status()
    {
        await using var database = new AccountsDatabase();
        await using var app = await AccountsTestApp.StartAsync(database);
        await app.Services.GetRequiredService<DirectoryStartCheck>().RunAsync();
        var status = app.Services.GetRequiredService<IDirectoryStatus>();
        Assert.That((status.IsEnabled, status.LastContact), Is.EqualTo((false, (DirectoryContact?)null)));
    }

    [Test]
    public async Task Only_a_question_changes_the_status()
    {
        using var log = new TestLog();
        // Nobody listens on this port.
        await using var services = TestDirectory.Start(new DirectoryLoginSettings
        {
            Enabled = true,
            Host = "127.0.0.1",
            Port = 1,
            LdapRoot = "DC=example",
            User = "reader",
            Password = "hidden",
            Timeout = TimeSpan.FromSeconds(2)
        }, log);
        var status = services.GetRequiredService<IDirectoryStatus>();
        var directory = services.GetRequiredService<IUserDirectory>();
        await directory.SignInAsync("ada", "");
        Assert.That((status.IsEnabled, status.LastContact), Is.EqualTo((true, (DirectoryContact?)null)), "an empty password is not sent");

        var before = DateTimeOffset.UtcNow;
        await directory.SignInAsync("ada", "wrong");
        Assert.That(status.LastContact?.Answered, Is.False);
        Assert.That(status.LastContact!.Time, Is.InRange(before, DateTimeOffset.UtcNow));
    }
}
