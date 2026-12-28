using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Tests.Accounts.Login.Directory;
using CommonLibraries.Tests.Infrastructure;
using CommonLibraries.Tests.Live;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Login.Windows;

/// <summary>Finds the people of Windows accounts in Samba as a domain controller. compose.yaml starts it.</summary>
[Category("Live")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[TestFixture(DirectoryType.ActiveDirectory)]
internal sealed class WindowsDirectoryLiveTests(DirectoryType type) : IDisposable
{
    private const string Domain = "ad.example.com";
    private const string Realm = "AD.EXAMPLE.COM";

    private readonly TestLog _log = new();
    private TestDirectory _directory = null!;

    [OneTimeSetUp]
    public static void NeedServers() => LiveTests.NeedServers();

    [SetUp]
    public void Start() => _directory = new TestDirectory(type);

    public void Dispose()
    {
        _directory?.Dispose();
        _log.Dispose();
    }

    [Test]
    public async Task The_identifier_and_the_name_of_an_account_find_its_person()
    {
        var name = TestDirectory.NewName();
        var person = _directory.AddPerson(name, null, ("userPrincipalName", $"{name}.lovelace@{Domain}"));
        await using var services = start();
        var user = await userAsync(services, d => d.FindBySidAsync(_directory.SidOf(person)));
        Assert.That(user!.UserName, Is.EqualTo(name));
        // Kerberos writes the domain in upper case, and the name as it was typed.
        foreach (var principal in new[] { $"{name}@{Realm}", $"{name.ToUpperInvariant()}@{Domain}", $"{name}.lovelace@{Realm}" })
            Assert.That((await userAsync(services, d => d.FindByPrincipalAsync(principal)))?.Id, Is.EqualTo(user.Id), principal);
        // The login with a password and the checks later know the person by the same id.
        Assert.That((await userAsync(services, d => d.FindAsync(user.Id)))?.UserName, Is.EqualTo(name));

        _directory.Disable(person);
        Assert.That((await askAsync(services, d => d.FindBySidAsync(_directory.SidOf(person)))).Answer, Is.EqualTo(DirectoryAnswer.Disabled));
        Assert.That((await askAsync(services, d => d.FindByPrincipalAsync($"{name}@{Realm}"))).Answer, Is.EqualTo(DirectoryAnswer.Disabled));
    }

    [Test]
    public async Task An_account_of_another_domain_finds_nobody()
    {
        var name = TestDirectory.NewName();
        var sid = _directory.SidOf(_directory.AddPerson(name));
        await using (var services = start())
        {
            // The same number in another domain.
            Assert.That((await askAsync(services, d => d.FindBySidAsync($"S-1-5-21-1-2-3-{sid.Split('-')[^1]}"))).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
            foreach (var principal in new[] { $"{name}@OTHER.EXAMPLE.COM", $"{name}@", name, $"HTTP/{name}@{Realm}", $"{name}@{Realm}@{Realm}", $"*@{Realm}" })
                Assert.That((await askAsync(services, d => d.FindByPrincipalAsync(principal))).Answer, Is.EqualTo(DirectoryAnswer.NotFound), principal);
        }
        // A global catalog has the people of other domains too. Only those of the domain in the settings can sign in.
        await using var other = start("other.example.com");
        Assert.That((await askAsync(other, d => d.FindBySidAsync(sid))).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
    }

    // Whoever may write a principal name could get a ticket with the name of another person in it. Samba refuses such a name, and not every
    // domain does. So this is OpenLDAP, which knows the two attributes from compose.yaml.
    [TestCase("")]
    [TestCase("@example.com")]
    public async Task A_name_that_a_second_entry_has_too_finds_nobody(string suffix)
    {
        using var directory = new TestDirectory(DirectoryType.OpenLdap);
        using var elsewhere = new TestDirectory(DirectoryType.OpenLdap);
        var name = TestDirectory.NewName();
        var person = directory.AddPerson(name);
        // It counts also outside of LdapRoot.
        var second = elsewhere.AddPerson(TestDirectory.NewName("eve"));
        directory.Set(person, "objectClass", "inetOrgPerson", "extensibleObject");
        elsewhere.Set(second, "objectClass", "inetOrgPerson", "extensibleObject");
        directory.Set(person, "sAMAccountName", name);
        await using var services = TestDirectory.Start(directory.Settings(), _log, "example.com");
        Assert.That((await askAsync(services, d => d.FindByPrincipalAsync($"{name}@EXAMPLE.COM"))).User?.UserName, Is.EqualTo(name));

        elsewhere.Set(second, "userPrincipalName", name + suffix);
        Assert.That((await askAsync(services, d => d.FindByPrincipalAsync($"{name}@EXAMPLE.COM"))).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
        Assert.That(_log.Text, Does.Contain($"Warning: Several entries of the directory have the name {name} as sAMAccountName"));
    }

    [Test]
    public async Task Somebody_outside_of_the_settings_is_not_found()
    {
        using var elsewhere = new TestDirectory(type);
        var name = TestDirectory.NewName();
        var sid = elsewhere.SidOf(elsewhere.AddPerson(name));
        await using var services = start();
        Assert.That((await askAsync(services, d => d.FindBySidAsync(sid))).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
        Assert.That((await askAsync(services, d => d.FindByPrincipalAsync($"{name}@{Realm}"))).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
    }

    private ServiceProvider start(string domain = Domain) => TestDirectory.Start(_directory.Settings(), _log, domain);

    private static async Task<DirectoryUser?> userAsync(IServiceProvider services, Func<IDirectoryService, Task<DirectoryResult>> question) =>
        (await askAsync(services, question)).User;

    private static Task<DirectoryResult> askAsync(IServiceProvider services, Func<IDirectoryService, Task<DirectoryResult>> question) =>
        question(services.GetRequiredService<IDirectoryService>());
}
