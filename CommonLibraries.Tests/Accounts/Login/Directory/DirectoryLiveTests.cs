using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using CommonLibraries.Accounts.Models.Accounts;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;
using CommonLibraries.Tests.Infrastructure;
using CommonLibraries.Tests.Live;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

/// <summary>What OpenLDAP and Samba as a domain controller have in common. compose.yaml starts them.</summary>
[Category("Live")]
[Parallelizable(ParallelScope.Self)] // The time limits of these tests leave no room for all of them at once.
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[TestFixture(DirectoryType.OpenLdap)]
[TestFixture(DirectoryType.ActiveDirectory)]
internal sealed class DirectoryLiveTests(DirectoryType type) : IDisposable
{
    private readonly TestLog _log = new();
    private TestDirectory _directory = null!;

    [OneTimeSetUp]
    public static void NeedServers() => LiveTests.NeedServers();

    [SetUp]
    public void Start() => _directory = new TestDirectory(type);

    [TearDown]
    public void ShowLog() => TestContext.Out.WriteLine(_log.Text);

    public void Dispose()
    {
        _directory?.Dispose();
        _log.Dispose();
    }

    [Test]
    public async Task A_person_signs_in([Values] DirectoryEncryption encryption)
    {
        const string commonName = "Lovelace, \"Ada\" #1 (é*)\\";
        var name = TestDirectory.NewName("Ada");
        _directory.AddPerson(name, commonName, ("mail", "ada@example.com"), ("displayName", "Ada Lovelace"));
        await using var services = start(_directory.Settings(encryption));
        var result = await signIn(services, name.ToUpperInvariant() + " ");
        Assert.That(result.Answer, Is.EqualTo(DirectoryAnswer.Found));
        var user = result.User!;
        Assert.Multiple(() =>
        {
            Assert.That(Guid.TryParse(user.Id, out _), user.Id);
            Assert.That(user.UserName, Is.EqualTo(name));
            Assert.That(user.DisplayName, Is.EqualTo(type == DirectoryType.OpenLdap ? commonName : "Ada Lovelace"));
            Assert.That(user.Email, Is.EqualTo("ada@example.com"));
            Assert.That(user.Permissions, Is.Empty);
        });
        var again = (await find(services, user.Id)).User;
        Assert.That(again, Is.Not.Null);
        // Records compare lists by reference.
        Assert.That(again! with { Permissions = user.Permissions }, Is.EqualTo(user));
    }

    [TestCase("wrong")]
    [TestCase("")]
    [TestCase("\0")]
    [TestCase("\0wrong")]
    [TestCase(TestDirectory.Password + "\0")]
    public async Task A_wrong_password_is_refused(string password)
    {
        var name = TestDirectory.NewName();
        _directory.AddPerson(name);
        await using var services = start(_directory.Settings());
        Assert.That((await signIn(services, name, password)).Answer, Is.EqualTo(DirectoryAnswer.WrongPassword));
    }

    [TestCase("*")]
    [TestCase("ad*")]
    [TestCase("ada)(objectClass=*")]
    [TestCase("*)(|(objectClass=*")]
    [TestCase("ada\\2a")]
    [TestCase("ada\0")]
    [TestCase("ada\\")]
    [TestCase("nobody")]
    [TestCase(" ")]
    public async Task A_name_is_never_a_pattern(string name)
    {
        _directory.AddPerson(TestDirectory.NewName());
        await using var services = start(_directory.Settings());
        Assert.That((await signIn(services, name)).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
    }

    [Test]
    public async Task Special_characters_in_a_name_match_literally()
    {
        // Active Directory allows no * and \ in login names.
        var name = TestDirectory.NewName(type == DirectoryType.OpenLdap ? "a*(b)\\c" : "a(b)é");
        _directory.AddPerson(name);
        await using var services = start(_directory.Settings());
        Assert.That((await signIn(services, name)).User?.UserName, Is.EqualTo(name));
    }

    [Test]
    public async Task A_disabled_person_is_told_apart()
    {
        var name = TestDirectory.NewName();
        var person = _directory.AddPerson(name);
        await using var services = start(_directory.Settings());
        var id = (await signIn(services, name)).User!.Id;
        _directory.Disable(person);
        Assert.That((await signIn(services, name)).Answer, Is.EqualTo(DirectoryAnswer.Disabled));
        Assert.That((await find(services, id)).Answer, Is.EqualTo(DirectoryAnswer.Disabled));
    }

    [Test]
    public async Task A_renamed_person_keeps_the_id_and_a_new_one_with_the_old_name_gets_another()
    {
        string oldName = TestDirectory.NewName(), newName = TestDirectory.NewName();
        var person = _directory.AddPerson(oldName);
        await using var services = start(_directory.Settings());
        var id = (await signIn(services, oldName)).User!.Id;
        _directory.Rename(person, newName);
        var other = _directory.AddPerson(oldName);
        var otherId = (await signIn(services, oldName)).User!.Id;
        _directory.Delete(other);
        Assert.That(otherId, Is.Not.EqualTo(id));
        Assert.That((await find(services, id)).User?.UserName, Is.EqualTo(newName));
        Assert.That((await find(services, otherId)).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
        Assert.That((await find(services, "*")).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
    }

    [Test]
    public async Task Groups_and_names_in_the_settings_give_permissions()
    {
        var name = TestDirectory.NewName();
        var person = _directory.AddPerson(name);
        var settings = _directory.Settings();
        settings.AdminUsers = ["", name.ToUpperInvariant()];
        // The permission gets the application's spelling. The second group has another member.
        settings.PermissionGroups = new()
        {
            ["STOCKREADER"] = [$"CN=nobody,{_directory.LdapRoot}", _directory.AddGroup(person)],
            ["SuperAdmin"] = [_directory.AddGroup(_directory.LdapRoot)]
        };
        await using var services = start(settings);
        Assert.That((await signIn(services, name)).User?.Permissions, Is.EquivalentTo(new[]
        {
            new DirectoryPermission("StockReader", AccountPermissionSource.Directory), new DirectoryPermission("SuperAdmin", AccountPermissionSource.Settings)
        }));
    }

    [Test]
    public async Task Many_people_sign_in_at_once([Values] DirectoryEncryption encryption)
    {
        var names = Enumerable.Range(0, 5).Select(_ => TestDirectory.NewName()).ToArray();
        foreach (var name in names)
            _directory.AddPerson(name);
        var settings = _directory.Settings(encryption);
        // On Windows they wait for each other.
        settings.Timeout = TimeSpan.FromSeconds(60);
        await using var services = start(settings);
        var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(async i => (await signIn(services, names[i % 5])).User?.UserName));
        Assert.That(results, Is.EqualTo(Enumerable.Range(0, 40).Select(i => names[i % 5])));
    }

    [Test]
    public async Task A_certificate_that_is_not_trusted_gives_no_answer(
        [Values(DirectoryEncryption.Ldaps, DirectoryEncryption.StartTls)] DirectoryEncryption encryption, [Values] bool isForAnotherName)
    {
        var name = TestDirectory.NewName();
        _directory.AddPerson(name);
        var settings = _directory.Settings(encryption);
        if (isForAnotherName)
            settings.Host = "localhost";
        else
            settings.CaCertificatesPath = null;
        await using var services = start(settings);
        Assert.That((await signIn(services, name)).Answer, Is.EqualTo(DirectoryAnswer.NoAnswer));
        Assert.That(_log.Text, Does.Contain("The directory could not be asked").And.Not.Contain(TestDirectory.AdminPassword));
    }

    [Test]
    public async Task The_status_knows_the_last_answer()
    {
        var name = TestDirectory.NewName();
        _directory.AddPerson(name);
        await using var services = start(_directory.Settings());
        var status = services.GetRequiredService<IDirectoryStatus>();
        Assert.That(status.LastContact, Is.Null, "not asked yet");
        foreach (var password in new[] { TestDirectory.Password, "wrong" })
        {
            var before = DateTimeOffset.UtcNow;
            await signIn(services, name, password);
            Assert.That(status.LastContact?.Answered, Is.True, password);
            Assert.That(status.LastContact!.Time, Is.InRange(before, DateTimeOffset.UtcNow));
        }
    }

    [Test]
    public async Task A_server_that_hangs_does_not_hang_the_login([Values] DirectoryEncryption encryption)
    {
        // Accepts connections and never says a word.
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var settings = _directory.Settings(encryption);
        settings.Port = ((IPEndPoint)silent.LocalEndpoint).Port;
        settings.Timeout = TimeSpan.FromSeconds(2);
        await using var services = start(settings);
        var watch = Stopwatch.StartNew();
        Assert.That((await signIn(services, "ada")).Answer, Is.EqualTo(DirectoryAnswer.NoAnswer));
        Assert.That(services.GetRequiredService<IDirectoryStatus>().LastContact?.Answered, Is.False);
        TestContext.Out.WriteLine($"{encryption}: {watch.Elapsed}");
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(4)));
    }

    [Test]
    public async Task The_start_goes_on_without_the_directory()
    {
        var settings = _directory.Settings();
        settings.Port = 1;
        settings.Timeout = TimeSpan.FromSeconds(2);
        settings.AdminUsers = ["nobody"];
        await using var services = start(settings);
        Assert.That(() => check(services), Throws.Nothing);
        Assert.That(_log.Text, Does.Contain("Warning: The directory could not be asked"));
        Assert.That(services.GetRequiredService<IDirectoryStatus>().LastContact?.Answered, Is.False);
    }

    [Test]
    public async Task The_start_accepts_names_that_exist()
    {
        var name = TestDirectory.NewName();
        var settings = _directory.Settings(DirectoryEncryption.None);
        settings.AdminUsers = [name];
        settings.PermissionGroups = new() { ["SUPERADMIN"] = [_directory.AddGroup(_directory.AddPerson(name))] };
        await using var services = start(settings);
        Assert.That(() => check(services), Throws.Nothing);
        Assert.That(_log.Text, Does.Contain("Warning: LoginSettings:Directory:Encryption is None"));
        Assert.That(services.GetRequiredService<IDirectoryStatus>().LastContact?.Answered, Is.True);
    }

    [Test]
    public async Task A_login_name_gives_permissions_only_to_the_one_person_who_has_it()
    {
        // Active Directory keeps login names unique, and each person has one.
        onlyFor(DirectoryType.OpenLdap);
        var (ada, eve) = (TestDirectory.NewName(), TestDirectory.NewName("eve"));
        var (entryOfAda, entryOfEve) = (_directory.AddPerson(ada), _directory.AddPerson(eve));
        var settings = _directory.Settings();
        settings.AdminUsers = [ada.ToUpperInvariant()];
        settings.PermissionGroups = new() { ["StockReader"] = [_directory.AddGroup(ada, "posixGroup", "memberUid")] };
        await using var services = start(settings);
        DirectoryPermission[] both = [new("StockReader", AccountPermissionSource.Directory), new("SuperAdmin", AccountPermissionSource.Settings)];
        Assert.That((await signIn(services, ada)).User?.Permissions, Is.EquivalentTo(both));

        // Before and behind her own name, because groups that list login names are asked for the first one.
        foreach (var names in new string[][] { [ada, eve], [eve, ada] })
        {
            _directory.Set(entryOfEve, "uid", names);
            var user = (await signIn(services, eve)).User;
            Assert.That(user?.Permissions, Is.Empty, names[0]);
            Assert.That((await find(services, user!.Id)).User?.Permissions, Is.Empty, names[0]);
        }
        Assert.That(_log.Text, Does.Contain($"has the login name {ada}").IgnoreCase.And.Contain("LoginSettings:Directory:AdminUsers"));

        // A second name that nobody else has is fine.
        _directory.Set(entryOfEve, "uid", eve);
        _directory.Set(entryOfAda, "uid", ada, $"{ada}-2");
        Assert.That((await signIn(services, $"{ada}-2")).User?.Permissions, Is.EquivalentTo(both));
    }

    [Test]
    public async Task Wrong_groups_stop_the_start_and_are_named()
    {
        var settings = _directory.Settings();
        settings.PermissionGroups = new() { ["SuperAdmin"] = [$"CN=none,{_directory.LdapRoot}"], ["StockReader"] = ["Staff"] };
        var problem = await problemOf(settings);
        Assert.That(problem, Does.Contain($"LoginSettings:Directory:PermissionGroups:SuperAdmin names a group that the directory does not have: 'CN=none,{_directory.LdapRoot}'"));
        Assert.That(problem, Does.Contain("LoginSettings:Directory:PermissionGroups:StockReader names a group that the directory does not have: 'Staff'"));
    }

    [TestCase("OU=none,", true)]
    [TestCase("none", false)]
    [TestCase("DC=elsewhere,DC=org", false)]
    public async Task A_wrong_root_stops_the_start(string root, bool isBelowTheRoot)
    {
        var settings = _directory.Settings();
        settings.LdapRoot = isBelowTheRoot ? root + _directory.Root : root;
        Assert.That(await problemOf(settings), Does.Contain("LoginSettings:Directory:LdapRoot"));
    }

    [TestCase(null, "secret-of-the-service")]
    [TestCase("cn=nobody", TestDirectory.AdminPassword)]
    [TestCase("nobody", TestDirectory.AdminPassword)]
    public async Task A_service_account_that_cannot_sign_in_stops_the_start(string? userName, string password)
    {
        var settings = _directory.Settings();
        settings.User = userName ?? settings.User;
        settings.Password = password;
        Assert.That(await problemOf(settings), Does.Contain("LoginSettings:Directory:User").And.Contain("LoginSettings:Directory:Password")
            .And.Not.Contain(password));
    }

    [Test]
    public async Task Another_spelling_that_OpenLdap_accepts_finds_nobody()
    {
        onlyFor(DirectoryType.OpenLdap);
        var name = TestDirectory.NewName("ada lovelace");
        _directory.AddPerson(name);
        await using var services = start(_directory.Settings());
        Assert.That((await signIn(services, name)).Answer, Is.EqualTo(DirectoryAnswer.Found));
        Assert.That((await signIn(services, name.Replace(" ", "  "))).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
    }

    [Test]
    public async Task People_with_the_same_name_cannot_sign_in()
    {
        // Active Directory keeps login names unique.
        onlyFor(DirectoryType.OpenLdap);
        var name = TestDirectory.NewName();
        foreach (var commonName in new[] { "One", "Two", "Three" })
            _directory.AddPerson(name, commonName);
        await using var services = start(_directory.Settings());
        Assert.That((await signIn(services, name)).Answer, Is.EqualTo(DirectoryAnswer.NotFound));
        Assert.That(_log.Text, Does.Contain($"several people with the login name {name}"));
    }

    [TestCase("groupOfUniqueNames", "uniqueMember")]
    [TestCase("posixGroup", "memberUid")]
    public async Task OpenLdap_has_other_kinds_of_groups(string objectClass, string attribute)
    {
        onlyFor(DirectoryType.OpenLdap);
        var name = TestDirectory.NewName();
        var person = _directory.AddPerson(name);
        var settings = _directory.Settings();
        settings.PermissionGroups = new() { ["StockReader"] = [_directory.AddGroup(attribute == "memberUid" ? name : person, objectClass, attribute)] };
        await using var services = start(settings);
        Assert.That((await signIn(services, name)).User?.Permissions, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_expired_account_of_Active_Directory_is_disabled()
    {
        onlyFor(DirectoryType.ActiveDirectory);
        var name = TestDirectory.NewName();
        _directory.Set(_directory.AddPerson(name), "accountExpires", $"{DateTime.UtcNow.AddMinutes(-5).ToFileTimeUtc()}");
        await using var services = start(_directory.Settings());
        Assert.That((await signIn(services, name)).Answer, Is.EqualTo(DirectoryAnswer.Disabled));
    }

    [Test]
    public async Task Active_Directory_follows_groups_in_groups_and_the_primary_group()
    {
        onlyFor(DirectoryType.ActiveDirectory);
        var name = TestDirectory.NewName();
        var person = _directory.AddPerson(name);
        var domainUsers = $"CN=Domain Users,CN=Users,{_directory.Root}";
        Assert.That(await permissionsWith(_directory.AddGroup(_directory.AddGroup(_directory.AddGroup(person)))), Has.Count.EqualTo(1), "nested");
        Assert.That(await permissionsWith(domainUsers.ToLowerInvariant()), Has.Count.EqualTo(1), "primary");
        Assert.That(await permissionsWith(_directory.AddGroup(domainUsers)), Has.Count.EqualTo(1), "the primary group in a group");
        Assert.That(await permissionsWith($"CN=Domain Admins,CN=Users,{_directory.Root}"), Is.Empty);
        Assert.That(await permissionsWith("example\\domain users"), Has.Count.EqualTo(1), "with the short name of the domain");
        Assert.That(await permissionsWith("EXAMPLE\\Domain Admins"), Is.Empty);
        Assert.That(await permissionsWith("OTHER\\Domain Users"), Is.Empty);

        async Task<IReadOnlyList<DirectoryPermission>> permissionsWith(string group)
        {
            var settings = _directory.Settings();
            settings.PermissionGroups = new() { ["StockReader"] = [group] };
            await using var services = start(settings);
            return (await signIn(services, name)).User!.Permissions;
        }
    }

    [TestCase("EXAMPLE\\administrator", "EXAMPLE\\Domain Admins", null)]
    [TestCase("administrator@ad.example.com", "OTHER\\Domain Admins", "PermissionGroups:SuperAdmin")]
    [TestCase("administrator@ad.example.com", "EXAMPLE\\*", "PermissionGroups:SuperAdmin")]
    public async Task Active_Directory_has_short_names_with_the_domain(string user, string group, string? problem)
    {
        onlyFor(DirectoryType.ActiveDirectory);
        var settings = _directory.Settings();
        settings.User = user;
        settings.PermissionGroups = new() { ["SuperAdmin"] = [group] };
        if (problem != null)
            Assert.That(await problemOf(settings), Does.Contain(problem).And.Contain($"'{group}'"));
        else
        {
            await using var services = start(settings);
            Assert.That(() => check(services), Throws.Nothing);
            Assert.That(_log.Text, Is.Empty);
        }
    }

    private void onlyFor(DirectoryType needed)
    {
        if (type != needed)
            Assert.Ignore($"Only for {needed}.");
    }

    private async Task<string> problemOf(DirectoryLoginSettings settings)
    {
        await using var services = start(settings);
        var problem = await Assert.CatchAsync(() => check(services));
        Assert.That(problem, Is.InstanceOf<OptionsValidationException>());
        TestContext.Out.WriteLine(problem!.Message);
        return problem.Message;
    }

    private ServiceProvider start(DirectoryLoginSettings settings) => TestDirectory.Start(settings, _log);

    private static Task check(ServiceProvider services) => services.GetRequiredService<DirectoryStartCheck>().RunAsync();

    private static Task<DirectoryResult> signIn(ServiceProvider services, string name, string password = TestDirectory.Password) =>
        services.GetRequiredService<IDirectoryService>().SignInAsync(name, password);

    private static Task<DirectoryResult> find(ServiceProvider services, string id) => services.GetRequiredService<IDirectoryService>().FindAsync(id);
}
