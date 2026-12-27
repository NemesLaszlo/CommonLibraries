using CommonLibraries.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CommonLibraries.Tests.Accounts;

public class LoginSettingsTests
{
    private const string Google = "OAuth:Google:Enabled=true;OAuth:Google:ClientId=id;OAuth:Google:ClientSecret=hidden";
    private const string Directory = "Directory:Server=dc.example.com;Directory:SearchBase=DC=example;Directory:UserName=reader;Directory:Password=hidden";
    private const string Windows = "Windows:Enabled=true;Windows:Domain=example.com;" + Directory;
    private const string NoAdministrator = "Local:Enabled=false;Directory:Enabled=true;" + Directory;

    private AccountsDatabase _database = null!;

    [SetUp]
    public void Start() => _database = new AccountsDatabase();

    [TearDown]
    public async Task Stop() => await _database.DisposeAsync();

    [TestCase("")]
    [TestCase("PublicUrl=http://app.example.com")]
    [TestCase("PublicUrl=http://localhost:5080;" + Google)]
    [TestCase("PublicUrl=https://app.example.com;" + Google)]
    [TestCase("TrustedProxies:0=10.1.2.3;TrustedProxies:1=10.0.0.0/8;TrustedProxies:2=fd00::/8;TrustedProxies:3=::1")]
    [TestCase("Directory:Enabled=true;" + Directory)]
    [TestCase("Directory:AdminUsers:0=ada;" + NoAdministrator)]
    [TestCase("Directory:RoleGroups:Admin:0=CN=Admins,DC=example;" + NoAdministrator)]
    [TestCase(NoAdministrator + ";" + Google)]
    [TestCase("TrustedProxies:0=10.1.2.3;Windows:ProxyKeepsConnections=true;" + Windows)]
    [TestCase("OAuth:Okta:Enabled=true;OAuth:Okta:ClientId=id;OAuth:Okta:ClientSecret=hidden;OAuth:Okta:Issuer=https://example.okta.com")]
    public void Complete_settings_start_in_production(string settings) => Assert.That(() => start(settings), Throws.Nothing);

    [TestCase("Local:Enabled=false", "LoginSettings:Local:Enabled")]
    [TestCase("Local:RequireConfirmedEmail=true", "LoginSettings:Local:RequireConfirmedEmail")]
    [TestCase("Directory:Enabled=true", "LoginSettings:Directory:Server is missing", "LoginSettings:Directory:SearchBase is missing",
        "LoginSettings:Directory:UserName is missing", "LoginSettings:Directory:Password is missing")]
    [TestCase(NoAdministrator, "LoginSettings:Directory:AdminUsers", "LoginSettings:Directory:RoleGroups:Admin")]
    [TestCase("Directory:AdminUsers:0=;Directory:RoleGroups:Member:0=CN=Staff;" + NoAdministrator, "LoginSettings:Directory:AdminUsers")]
    [TestCase("Local:Enabled=false;" + Windows, "LoginSettings:Directory:AdminUsers")]
    [TestCase("Directory:Enabled=true;Directory:Port=70000;" + Directory, "LoginSettings:Directory:Port")]
    [TestCase("Directory:Enabled=true;Directory:StartTls=true;Directory:AllowUnencrypted=true;" + Directory, "LoginSettings:Directory:AllowUnencrypted")]
    [TestCase("Directory:Enabled=true;Directory:CaCertificatesPath=missing.pem;" + Directory, "LoginSettings:Directory:CaCertificatesPath")]
    [TestCase("Directory:Enabled=true;Directory:Timeout=00:00:00;" + Directory, "LoginSettings:Directory:Timeout")]
    [TestCase("Directory:Enabled=true;Directory:RoleGroups:Boss:0=CN=Bosses;" + Directory, "LoginSettings:Directory:RoleGroups", "'Boss'", "Member, Admin")]
    [TestCase("Directory:Enabled=true;DirectoryRecheckInterval=00:00:00;" + Directory, "LoginSettings:DirectoryRecheckInterval")]
    [TestCase("Directory:Enabled=true;DirectoryOfflineLimit=00:01:00;" + Directory, "LoginSettings:DirectoryOfflineLimit")]
    [TestCase("Windows:Enabled=true", "LoginSettings:Windows:Domain is missing", "LoginSettings:Directory:Server is missing")]
    [TestCase("Directory:Type=OpenLdap;" + Windows, "LoginSettings:Directory:Type")]
    [TestCase("TrustedProxies:0=10.1.2.3;" + Windows, "LoginSettings:TrustedProxies", "LoginSettings:Windows:ProxyKeepsConnections")]
    [TestCase("OAuth:Microsoft:Enabled=true", "LoginSettings:OAuth:Microsoft:ClientId is missing", "LoginSettings:OAuth:Microsoft:ClientSecret is missing",
        "LoginSettings:OAuth:Microsoft:TenantId is missing")]
    [TestCase("OAuth:Okta:Enabled=true;OAuth:Okta:ClientId=id;OAuth:Okta:ClientSecret=hidden;OAuth:Okta:Issuer=http://example.okta.com",
        "LoginSettings:OAuth:Okta:Issuer")]
    [TestCase("OAuth:SessionDuration=00:00:00", "LoginSettings:OAuth:SessionDuration")]
    [TestCase("PublicUrl=app.example.com", "LoginSettings:PublicUrl")]
    [TestCase("PublicUrl=ftp://app.example.com", "LoginSettings:PublicUrl")]
    [TestCase("PublicUrl=https://app.example.com?a=1", "LoginSettings:PublicUrl")]
    [TestCase("PublicUrl=http://app.example.com;" + Google, "LoginSettings:PublicUrl", "https://")]
    [TestCase("TrustedProxies:0=proxy.example.com", "LoginSettings:TrustedProxies", "'proxy.example.com'")]
    [TestCase("TrustedProxies:0=10", "LoginSettings:TrustedProxies", "'10'")]
    [TestCase("TrustedProxies:0=10.0.0.0/40", "LoginSettings:TrustedProxies", "'10.0.0.0/40'")]
    [TestCase("HubPaths:0=hubs", "LoginSettings:HubPaths", "'hubs'")]
    [TestCase("SessionDuration=00:00:00", "LoginSettings:SessionDuration")]
    [TestCase("SessionCheckInterval=-00:00:01", "LoginSettings:SessionCheckInterval")]
    [TestCase("Cookie:Name=my cookie", "LoginSettings:Cookie:Name")]
    [TestCase("Cookie:Name=__Host-session", "LoginSettings:Cookie:Name")]
    [TestCase("KeyCertificate:Path=missing.pfx", "LoginSettings:KeyCertificate:Path")]
    [TestCase("Limits:Window=00:00:00", "LoginSettings:Limits:Window")]
    [TestCase("Limits:MaxFailures=0", "LoginSettings:Limits:MaxFailures")]
    [TestCase("Limits:DirectoryMaxFailures=0", "LoginSettings:Limits:DirectoryMaxFailures")]
    [TestCase("Limits:DirectoryMaxFailuresPerName=0", "LoginSettings:Limits:DirectoryMaxFailuresPerName")]
    [TestCase("Limits:MaxFailuresPerClient=0", "LoginSettings:Limits:MaxFailuresPerClient")]
    [TestCase("Limits:MaxRequestsPerClient=-1", "LoginSettings:Limits:MaxRequestsPerClient")]
    [TestCase("Limits:MaxFailures=many", "LoginSettings:Limits:MaxFailures")]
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
            await using var app = await AccountsTestApp.StartAsync(_database, new() { ["PublicUrl"] = publicUrl },
                mail: new TestMailServer { IsSet = true }, environment: environment);
        }
        if (starts)
            Assert.That(startIt, Throws.Nothing);
        else
            Assert.That(startIt, Throws.InstanceOf<OptionsValidationException>().With.Message.Contains("LoginSettings:PublicUrl is missing"));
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
            add(b.Services, b.Configuration, accounts => accounts.UseTestDefaults());
        }, _ => { }), Throws.InstanceOf<OptionsValidationException>().With.Message.Contains(expected));

    [Test]
    public void An_error_without_a_code_is_refused() =>
        refuse(a => a.UseTestDefaults().MapErrors(e => e == AccountError.NotSignedIn ? TestError.General : throw new ArgumentException("?")),
            "MapErrors has no code for AccountError.NotAllowed");

    [Test]
    public void Error_codes_are_needed() => refuse(a => a.Roles("Admin"), "MapErrors is missing");

    [TestCase("Roles is missing")]
    [TestCase("needs another name", "Member", " ")]
    [TestCase("needs another name", "Member,Admin")]
    [TestCase("Two roles have the same name", "admin", "Admin")]
    public void Roles_need_names_that_differ(string expected, params string[] roles) => refuse(a => a.UseTestDefaults().Roles(roles), expected);

    private static void refuse(Action<AccountsBuilder<TestError, NewMember>> configure, string expected) =>
        Assert.That(() => add(new ServiceCollection(), new ConfigurationBuilder().Build(), configure),
            Throws.InvalidOperationException.With.Message.Contains(expected));

    private static void add(IServiceCollection services, IConfiguration configuration, Action<AccountsBuilder<TestError, NewMember>> configure) =>
        services.Common().Accounts.Add<TestError, AccountsTestDbContext, NewMember>(configuration, configure);

    private async Task start(string settings)
    {
        await using WebApplication app = await AccountsTestApp.StartAsync(_database, settings.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Split('=', 2)).ToDictionary(s => s[0], s => (string?)s[1]));
    }
}
