using System.Net;
using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static CommonLibraries.Tests.Accounts.Login.Directory.DirectoryTestApp;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>What happens to people who are signed in when the directory changes, or is away.</summary>
[Parallelizable(ParallelScope.All)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class DirectoryRecheckTests : IAsyncDisposable
{
    private readonly DirectoryTestApp _test = new();

    public async ValueTask DisposeAsync()
    {
        await _test.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Test]
    public async Task The_directory_is_asked_again_after_a_while_and_once_for_many_requests()
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync();
        var (first, _) = await EnterAsync(app, "ada");
        var (second, _) = await EnterAsync(app, "ada");
        _test.Clock.Ahead = TimeSpan.FromMinutes(14);
        Assert.That(await app.StatusOfAsync("test/member", first), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Directory.Questions, Is.Zero);

        // Both sessions come at once, and find the same question.
        _test.Clock.Ahead = TimeSpan.FromMinutes(20);
        var answer = new TaskCompletionSource();
        _test.Directory.Wait = answer.Task;
        var requests = new[] { first, second, first, second }.Select(cookie => app.StatusOfAsync("test/member", cookie)).ToArray();
        await Task.Delay(300);
        Assert.That(requests.Any(r => r.IsCompleted), Is.False);
        answer.SetResult();
        Assert.That(await Task.WhenAll(requests), Has.All.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Directory.Questions, Is.EqualTo(1));

        _test.Clock.Ahead = TimeSpan.FromMinutes(34);
        Assert.That(await app.StatusOfAsync("test/member", first), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Directory.Questions, Is.EqualTo(1), "the time counts from the last answer");
    }

    [Test]
    public async Task Changed_groups_count_without_a_new_sign_in()
    {
        _test.Directory.Set("1", "ada", null, null, ReaderByGroup);
        await using var app = await _test.StartAsync();
        var (cookie, _) = await EnterAsync(app, "ada");
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.Forbidden));
        _test.Directory.Set("1", "ada", null, null, AdminByGroup);
        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await _test.EventsAsync(), Is.EqualTo(["Created self +StockReader", "PermissionsChanged nobody +SuperAdmin -StockReader by Directory"]));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Somebody_who_is_disabled_or_gone_loses_all_sessions(bool isDisabled)
    {
        _test.Directory.Set("1", "ada");
        _test.Directory.Set("2", "ben");
        await using var app = await _test.StartAsync();
        var (first, _) = await EnterAsync(app, "ada");
        await EnterAsync(app, "ada");
        var (other, _) = await EnterAsync(app, "ben");
        if (isDisabled)
            _test.Directory.Disabled["1"] = true;
        else
            _test.Directory.Remove("1");
        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await app.StatusOfAsync("test/member", first), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await app.StatusOfAsync("test/member", other), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Log.Text, Does.Contain(isDisabled ? "is disabled in the directory" : "does not have the person any more"));
        await using var db = _test.Database.Open();
        Assert.That(await db.AccountSessions.CountAsync(s => s.Revoked == null), Is.EqualTo(1));

        // Only administrators of the application disable an account. When the directory has the person again, everything is as before.
        Assert.That(await db.Accounts.AnyAsync(a => a.Disabled), Is.False);
        _test.Directory.Disabled.Clear();
        _test.Directory.Set("1", "ada");
        await EnterAsync(app, "ada");
    }

    [Test]
    public async Task Without_an_answer_people_go_on_until_the_limit()
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync();
        var (first, _) = await EnterAsync(app, "ada");
        var (second, _) = await EnterAsync(app, "ada");
        _test.Directory.Always = new DirectoryResult(DirectoryAnswer.NoAnswer);
        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await app.StatusOfAsync("test/member", first), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await app.StatusOfAsync("test/member", second), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Directory.Questions, Is.EqualTo(1), "not each request waits for a directory that is away");

        _test.Clock.Ahead = TimeSpan.FromHours(7.9);
        Assert.That(await app.StatusOfAsync("test/member", first), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Directory.Questions, Is.EqualTo(2));
        _test.Clock.Ahead = TimeSpan.FromHours(8.1);
        Assert.That(await app.StatusOfAsync("test/member", first), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(_test.Log.Text, Does.Contain("LoginSettings:Directory:OfflineLimit"));
    }

    [Test]
    public async Task When_the_directory_is_switched_off_its_people_go_on_until_the_limit()
    {
        _test.Directory.Set("1", "ada");
        await using var before = await _test.StartAsync();
        var (cookie, _) = await EnterAsync(before, "ada");
        await using var after = await _test.StartAsync(new() { ["Directory:Enabled"] = "false" });
        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await after.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        _test.Clock.Ahead = TimeSpan.FromHours(8.1);
        Assert.That(await after.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(_test.Directory.Questions, Is.Zero);
    }

    [Test]
    public async Task An_answer_that_cannot_be_saved_does_not_stop_the_request()
    {
        _test.Directory.Set("1", "ada");
        await using var app = await _test.StartAsync();
        var (cookie, _) = await EnterAsync(app, "ada");
        _test.Directory.Set("1", "ada", null, null, AdminByGroup);
        _test.Broken.Kind = AccountEventKind.PermissionsChanged;
        _test.Clock.Ahead = TimeSpan.FromMinutes(16);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Log.Text, Does.Contain("could not be saved").And.Contain("The audit is full."));
        Assert.That(await _test.PermissionsOfAsync("ada"), Is.Empty);

        _test.Broken.Kind = null;
        _test.Clock.Ahead = TimeSpan.FromMinutes(22);
        Assert.That(await app.StatusOfAsync("test/admin", cookie), Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Local_accounts_are_not_asked_about()
    {
        await using var app = await _test.StartAsync();
        var cookie = await app.SignInAsync((await _test.Database.AddAccountAsync()).Id);
        _test.Clock.Ahead = TimeSpan.FromHours(9);
        Assert.That(await app.StatusOfAsync("test/member", cookie), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_test.Directory.Questions, Is.Zero);
    }
}
