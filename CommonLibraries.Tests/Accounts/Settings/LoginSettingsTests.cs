using CommonLibraries.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts.Settings;

public class LoginSettingsTests
{
    private const string Google = "OAuthSettings:Google:Enabled=true;OAuthSettings:Google:AppId=id;OAuthSettings:Google:AppSecret=hidden";
    private const string Okta = "OAuthSettings:Okta:Enabled=true;OAuthSettings:Okta:AppId=id;OAuthSettings:Okta:AppSecret=hidden;OAuthSettings:Okta:OktaDomain=https://example.okta.com";
    private const string Directory = "Directory:Host=dc.example.com;Directory:LdapRoot=OU=Staff,DC=example,DC=com;Directory:User=reader;Directory:Password=hidden";
    private const string Windows = "Windows:Enabled=true;Windows:Domain=example.com;" + Directory;
    private const string NoAdministrator = "Local:Enabled=false;Directory:Enabled=true;" + Directory;

    private AccountsDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AccountsDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [TestCase("")]
    [TestCase("HttpSettings:PublicUrl=http://app.example.com")]
    [TestCase("HttpSettings:PublicUrl=http://localhost:5080;" + Google)]
    [TestCase("HttpSettings:PublicUrl=https://app.example.com;" + Google)]
    [TestCase("HttpSettings:TrustedProxies:0=10.1.2.3;HttpSettings:TrustedProxies:1=10.0.0.0/8;HttpSettings:TrustedProxies:2=fd00::/8;HttpSettings:TrustedProxies:3=::1")]
    [TestCase("Directory:Enabled=true;" + Directory)]
    [TestCase("Directory:AdminUsers:0=ada;" + NoAdministrator)]
    [TestCase("Directory:PermissionGroups:SuperAdmin:0=CN=Admins,DC=example;" + NoAdministrator)]
    [TestCase("Directory:PermissionGroups:SUPERADMIN:0=CN=Admins,DC=example;" + NoAdministrator)]
    [TestCase(NoAdministrator + ";" + Google)]
    [TestCase("HttpSettings:TrustedProxies:0=10.1.2.3;Windows:ProxyKeepsConnections=true;" + Windows)]
    [TestCase("Windows:Enabled=true;Windows:Domain=Corp.Example.com ;" + Directory)]
    [TestCase(Okta)]
    public void Complete_settings_start_in_production(string settings) => Assert.That(() => start(settings), Throws.Nothing);

    [TestCase("Local:Enabled=false", "LoginSettings:Local:Enabled")]
    [TestCase("Local:RequireConfirmedEmail=true", "LoginSettings:Local:RequireConfirmedEmail")]
    [TestCase("Directory:Enabled=true", "LoginSettings:Directory:Host is missing", "LoginSettings:Directory:LdapRoot is missing",
        "LoginSettings:Directory:User is missing", "LoginSettings:Directory:Password is missing")]
    [TestCase(NoAdministrator, "LoginSettings:Directory:AdminUsers", "LoginSettings:Directory:PermissionGroups:SuperAdmin")]
    [TestCase("Directory:AdminUsers:0=;Directory:PermissionGroups:StockReader:0=CN=Staff;" + NoAdministrator, "LoginSettings:Directory:AdminUsers")]
    [TestCase("Local:Enabled=false;" + Windows, "LoginSettings:Directory:AdminUsers")]
    [TestCase("Directory:Enabled=true;Directory:Port=70000;" + Directory, "LoginSettings:Directory:Port")]
    [TestCase("Directory:Enabled=true;Directory:Encryption=Tls;" + Directory, "LoginSettings:Directory:Encryption")]
    [TestCase("Directory:Enabled=true;Directory:Names:UserFilter=objectClass:person;" + Directory, "LoginSettings:Directory:Names:UserFilter")]
    [TestCase("Directory:Enabled=true;Directory:CaCertificatesPath=missing.pem;" + Directory, "LoginSettings:Directory:CaCertificatesPath")]
    [TestCase("Directory:Enabled=true;Directory:Timeout=00:00:00;" + Directory, "LoginSettings:Directory:Timeout")]
    [TestCase("Directory:Enabled=true;Directory:PermissionGroups:Boss:0=CN=Bosses;" + Directory, "LoginSettings:Directory:PermissionGroups", "'Boss'", "StockAdmin, StockReader")]
    [TestCase("Directory:Enabled=true;Directory:PermissionGroups:Public:0=CN=Staff;" + Directory, "PermissionGroups names Public, which everybody who is signed in has")]
    [TestCase("Directory:Enabled=true;Directory:RecheckInterval=00:00:00;" + Directory, "LoginSettings:Directory:RecheckInterval")]
    [TestCase("Directory:Enabled=true;Directory:OfflineLimit=00:01:00;" + Directory, "LoginSettings:Directory:OfflineLimit")]
    [TestCase("Windows:Enabled=true", "LoginSettings:Windows:Domain is missing", "LoginSettings:Directory:Host is missing")]
    [TestCase("Directory:Type=OpenLdap;" + Windows, "LoginSettings:Directory:Type")]
    [TestCase("Windows:Enabled=true;Windows:Domain=corp.example.org;" + Directory, "LoginSettings:Windows:Domain is 'corp.example.org'", "'example.com'")]
    [TestCase("HttpSettings:TrustedProxies:0=10.1.2.3;" + Windows, "HttpSettings:TrustedProxies", "LoginSettings:Windows:ProxyKeepsConnections")]
    [TestCase("OAuthSettings:Microsoft:Enabled=true", "LoginSettings:OAuthSettings:Microsoft:AppId is missing", "LoginSettings:OAuthSettings:Microsoft:AppSecret is missing",
        "LoginSettings:OAuthSettings:Microsoft:TenantId is missing")]
    [TestCase("OAuthSettings:Okta:Enabled=true;OAuthSettings:Okta:AppId=id;OAuthSettings:Okta:AppSecret=hidden;OAuthSettings:Okta:OktaDomain=http://example.okta.com",
        "LoginSettings:OAuthSettings:Okta:OktaDomain")]
    [TestCase(Okta + ";OAuthSettings:Okta:IssuerUrl=example.okta.com", "LoginSettings:OAuthSettings:Okta:IssuerUrl")]
    [TestCase("OAuthSettings:SessionDuration=00:00:00", "LoginSettings:OAuthSettings:SessionDuration")]
    [TestCase("HttpSettings:PublicUrl=app.example.com", "HttpSettings:PublicUrl")]
    [TestCase("HttpSettings:PublicUrl=ftp://app.example.com", "HttpSettings:PublicUrl")]
    [TestCase("HttpSettings:PublicUrl=https://app.example.com?a=1", "HttpSettings:PublicUrl")]
    [TestCase("HttpSettings:PublicUrl=http://app.example.com;" + Google, "HttpSettings:PublicUrl", "https://")]
    [TestCase("HttpSettings:TrustedProxies:0=proxy.example.com", "HttpSettings:TrustedProxies", "'proxy.example.com'")]
    [TestCase("HttpSettings:TrustedProxies:0=10", "HttpSettings:TrustedProxies", "'10'")]
    [TestCase("HttpSettings:TrustedProxies:0=10.0.0.0/40", "HttpSettings:TrustedProxies", "'10.0.0.0/40'")]
    [TestCase("SessionDuration=00:00:00", "LoginSettings:SessionDuration")]
    [TestCase("SessionCheckInterval=00:00:00.9", "LoginSettings:SessionCheckInterval")]
    [TestCase("SessionCheckInterval=2.00:00:00", "LoginSettings:SessionCheckInterval")]
    [TestCase("KeyCertificate:Path=missing.pfx", "LoginSettings:KeyCertificate:Path")]
    [TestCase("Limits:Window=00:00:00", "LoginSettings:Limits:Window")]
    [TestCase("Limits:LocalMaxFailures=0", "LoginSettings:Limits:LocalMaxFailures")]
    [TestCase("Limits:DirectoryMaxFailures=0", "LoginSettings:Limits:DirectoryMaxFailures")]
    [TestCase("Limits:DirectoryMaxFailuresFromAllClients=0", "LoginSettings:Limits:DirectoryMaxFailuresFromAllClients")]
    [TestCase("Limits:MaxFailuresPerClient=0", "LoginSettings:Limits:MaxFailuresPerClient")]
    [TestCase("Limits:MaxRequestsPerClient=-1", "LoginSettings:Limits:MaxRequestsPerClient")]
    [TestCase("Limits:LocalMaxFailures=many", "LoginSettings:Limits:LocalMaxFailures")]
    public async Task Wrong_settings_stop_the_start_and_are_named(string settings, params string[] expected)
    {
        var message = (await Assert.CatchAsync(() => start(settings)))!.Message;
        Assert.Multiple(() =>
        {
            foreach (var part in expected)
                Assert.That(message, Does.Contain(part));
            Assert.That(message, Does.Not.Contain("hidden"));
        });
    }

    [TestCase("Production", null, false)]
    [TestCase("Production", "https://app.example.com", true)]
    [TestCase("Development", null, true)]
    public void Emails_need_the_public_address(string environment, string? publicUrl, bool starts)
    {
        async Task startIt()
        {
            await using var app = await AccountsTestApp.StartAsync(_database, new() { ["HttpSettings:PublicUrl"] = publicUrl },
                mail: new TestMailServer { IsSet = true }, environment: environment);
        }
        if (starts)
            Assert.That(startIt, Throws.Nothing);
        else
            Assert.That(startIt, Throws.InstanceOf<OptionsValidationException>().With.Message.Contains("HttpSettings:PublicUrl is missing"));
    }

    [Test]
    public void Without_a_mail_server_no_address_is_needed() =>
        Assert.That(async () => await (await AccountsTestApp.StartAsync(_database, mail: new TestMailServer())).DisposeAsync(), Throws.Nothing);

    // Without UseAccounts and InitializeAccountsAsync, which would read the settings too.
    [TestCase("ForwardedHeaders_Enabled", "true", "ASPNETCORE_FORWARDEDHEADERS_ENABLED")]
    [TestCase("LoginSettings:Local:Enabled", "false", "LoginSettings:Local:Enabled")]
    public void The_start_itself_checks_the_settings(string setting, string value, string expected) =>
        Assert.That(() => TestApp.StartAsync(b =>
        {
            b.Configuration[setting] = value;
            add(b.Services, b.Configuration);
        }, _ => { }), Throws.InstanceOf<OptionsValidationException>().With.Message.Contains(expected));

    [TestCase("Directory:Enabled=true;" + Directory, "LoginSettings:Directory")]
    [TestCase(Windows, "LoginSettings:Windows")]
    [TestCase(Okta, "LoginSettings:OAuthSettings:Okta")]
    public async Task Logins_of_a_company_need_an_application_that_supports_them(string settings, string login)
    {
        var refused = await Assert.CatchAsync<OptionsValidationException>(() => start(settings, companyLogins: false));
        Assert.That(refused!.Message, Is.EqualTo($"This application does not support {login}. Set {login}:Enabled to false."));
        Assert.That(() => start(settings), Throws.Nothing);
    }

    [Test]
    public void Other_logins_work_in_every_application() => Assert.That(() => start(Google, companyLogins: false), Throws.Nothing);

    [Test]
    public async Task The_log_names_the_login_methods()
    {
        using var log = new TestLog();
        // The second setting is misspelt.
        await using var app = await AccountsTestApp.StartAsync(_database, new()
        {
            ["OAuthSettings:Google:Enabled"] = "true",
            ["OAuthSettings:Google:AppId"] = "id",
            ["OAuthSettings:Google:AppSecret"] = "hidden",
            ["Local:AllowRegistrations"] = "false"
        }, log: log);
        Assert.That(log.Text, Does.Contain("Information: Login methods: local, google. Registration is open"));
        Assert.That(log.Text, Does.Not.Contain("hidden"));
    }

    [Test]
    public async Task A_forgotten_step_stops_the_start([Values] bool initialize)
    {
        await _database.MigrateAsync();
        var problem = await Assert.CatchAsync(() => TestApp.StartAsync(b =>
        {
            b.AddTestControllers();
            b.Services.AddDbContext<AccountsTestDbContext>(_database.Configure);
            add(b.Services, b.Configuration);
        }, _ => { }, prepare: app => initialize ? app.Services.InitializeAccountsAsync() : Task.CompletedTask));
        Assert.That(problem!.Message, Does.Contain(initialize ? "app.Common().UseAccounts()" : "app.Services.InitializeAccountsAsync()"));
    }

    [Test]
    public void Every_error_needs_a_code() => Assert.That(() => add(new ServiceCollection(), new ConfigurationBuilder().Build(),
            mapError: e => e == AccountError.NotSignedIn ? TestError.General : throw new ArgumentException("?")),
        Throws.InvalidOperationException.With.Message.Contains("no code for AccountError.NotAllowed"));

    [Test]
    public void Every_error_has_a_status_code()
    {
        var errors = new AccountErrors<TestError>(AccountsTestApp.MapError);
        Assert.That(Enum.GetValues<AccountError>().Select(e => errors.Create(e, "").StatusCode), Is.EqualTo([401, 403, 403, 404, 400, 400, 400, 403, 409, 409, 429, 409, 403, 409, 503]));
    }

    [TestCase("")]
    [TestCase("My Shop")]
    [TestCase("__Host-shop")]
    [TestCase("b\u00fccher")]
    public void The_name_of_the_application_has_to_fit_into_a_cookie(string name) =>
        Assert.That(() => add(new ServiceCollection(), new ConfigurationBuilder().Build(), name), Throws.ArgumentException.With.Message.Contains($"'{name}'"));

    private static void add(IServiceCollection services, IConfiguration configuration, string name = AccountsTestApp.Name, Func<AccountError, TestError>? mapError = null) =>
        services.Common().AddAccounts<TestError, AccountsTestDbContext, TestPermission>(configuration, name, mapError ?? AccountsTestApp.MapError, TestPermissionTree.Tree);

    private async Task start(string settings, bool companyLogins = true)
    {
        await using var app = await AccountsTestApp.StartAsync(_database, settings.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Split('=', 2)).ToDictionary(s => s[0], s => (string?)s[1]), accounts: a =>
        {
            if (companyLogins)
                a.AllowCompanyLogins();
        });
    }
}
