using CommonLibraries.Accounts.Services.Login.OAuth;
using Microsoft.AspNetCore.WebUtilities;

namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>Who somebody is, by what the providers themselves write about their tokens.</summary>
[Parallelizable(ParallelScope.All)]
public class ProviderUserTests
{
    private const string Tenant = "11111111-2222-3333-4444-555555555555";
    private const string OtherTenant = "66666666-7777-8888-9999-000000000000";
    private const string PrivateAccounts = "9188040d-6c67-4c5b-b112-36a304b66dad";
    private const string Person = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";

    [Test]
    public async Task Google_knows_people_by_sub()
    {
        using var google = new StandInProvider { Issuer = "https://accounts.google.com" };
        set(google, ("name", "Ada Lovelace"), ("email", "ada@gmail.com"), ("email_verified", true));
        var (user, _, asked) = await signInAsync("google", ProviderTestApp.On("Google"), google);
        Assert.Multiple(() =>
        {
            Assert.That(user, Is.EqualTo(new ProviderUser("google", "https://accounts.google.com", "ada-1", "ada", "Ada Lovelace", "ada@gmail.com", true)));
            Assert.That(asked[0], Is.EqualTo("https://accounts.google.com/.well-known/openid-configuration"));
            Assert.That(asked, Has.None.Contains("userinfo"));
        });
    }

    [Test]
    public async Task Google_has_two_names_and_people_stay_the_same()
    {
        using var google = new StandInProvider { Issuer = "https://accounts.google.com" };
        set(google, ("iss", "accounts.google.com"));
        var (user, _, _) = await signInAsync("google", ProviderTestApp.On("Google"), google);
        Assert.That(user, Is.EqualTo(new ProviderUser("google", "https://accounts.google.com", "ada-1", null, null, null, false)));
    }

    [TestCase("ada@gmail.com", true, null, true)]
    [TestCase("Ada@GMAIL.com", true, null, true)]
    [TestCase("ada@example.com", true, "example.com", true)]
    [TestCase("ada@example.com", true, null, false, Description = "an address of another company, which can belong to somebody else by now")]
    [TestCase("ada@gmail.com", false, null, false)]
    [TestCase("ada@example.com", false, "example.com", false)]
    [TestCase("ada@gmail.com.example.com", true, null, false)]
    [TestCase("ada@gmail.com", null, null, false)]
    public async Task Google_vouches_for_its_own_addresses(string email, bool? verified, string? organization, bool isConfirmed)
    {
        using var google = new StandInProvider { Issuer = "https://accounts.google.com" };
        set(google, ("email", email), ("email_verified", verified), ("hd", organization));
        var (user, _, _) = await signInAsync("google", ProviderTestApp.On("Google"), google);
        Assert.That((user?.Email, user?.IsEmailConfirmed), Is.EqualTo((email, isConfirmed)));
    }

    [TestCase(Tenant, Tenant, TestName = "One tenant")]
    [TestCase("example.onmicrosoft.com", Tenant, TestName = "One tenant by its domain")]
    [TestCase("organizations", OtherTenant, TestName = "All tenants")]
    [TestCase("common", OtherTenant, TestName = "All accounts")]
    [TestCase("common", PrivateAccounts, TestName = "A private account")]
    public async Task Microsoft_knows_people_by_tenant_and_oid(string setting, string tenant)
    {
        using var microsoft = microsoftFor(setting, tenant);
        set(microsoft, ("name", "Ada Lovelace"), ("preferred_username", "ada.l@example.com"), ("email", "ada@example.com"), ("email_verified", true),
            ("xms_edov", true));
        var (user, _, asked) = await signInAsync("microsoft", ProviderTestApp.On("Microsoft", $"TenantId={setting}"), microsoft);
        Assert.Multiple(() =>
        {
            Assert.That(user, Is.EqualTo(new ProviderUser("microsoft", tenant, Person, "ada.l", "Ada Lovelace", "ada@example.com", false)));
            Assert.That(asked[0], Is.EqualTo($"https://login.microsoftonline.com/{setting}/v2.0/.well-known/openid-configuration"));
        });
    }

    [Test]
    public async Task Microsoft_ids_are_always_written_the_same_way()
    {
        using var microsoft = microsoftFor("common", Tenant);
        set(microsoft, ("oid", Person.ToUpperInvariant()));
        var (user, _, _) = await signInAsync("microsoft", ProviderTestApp.On("Microsoft", "TenantId=common"), microsoft);
        Assert.That(user?.Subject, Is.EqualTo(Person));
    }

    [Test]
    public async Task A_phone_number_does_not_become_a_user_name()
    {
        using var microsoft = microsoftFor("common", PrivateAccounts);
        set(microsoft, ("preferred_username", "+3612345678"));
        var (user, _, _) = await signInAsync("microsoft", ProviderTestApp.On("Microsoft", "TenantId=common"), microsoft);
        Assert.That((user?.Subject, user?.UserName), Is.EqualTo((Person, (string?)null)));
    }

    [TestCase(Tenant, OtherTenant, OtherTenant, "from another tenant than TenantId asks for")]
    [TestCase("organizations", OtherTenant, Tenant, "or than the token itself says")]
    [TestCase("common", OtherTenant, Tenant, "or than the token itself says")]
    [TestCase(Tenant, Tenant, OtherTenant, "or than the token itself says")]
    [TestCase("organizations", PrivateAccounts, PrivateAccounts, "a private account")]
    [TestCase("common", "{tenantid}", "{tenantid}", "has no tenant")]
    [TestCase("common", Tenant, null, "has no tenant")]
    public async Task Microsoft_tokens_of_a_wrong_tenant_are_refused(string setting, string issuer, string? tenant, string line)
    {
        using var microsoft = microsoftFor(setting, issuer);
        set(microsoft, ("tid", tenant));
        var (user, error, _) = await signInAsync("microsoft", ProviderTestApp.On("Microsoft", $"TenantId={setting}"), microsoft, line);
        Assert.That((user, error), Is.EqualTo(((ProviderUser?)null, "failed")));
    }

    [TestCase(null)]
    [TestCase("ada@example.com")]
    public async Task Microsoft_tokens_without_a_person_are_refused(string? id)
    {
        using var microsoft = microsoftFor("common", Tenant);
        set(microsoft, ("oid", id));
        var (user, error, _) = await signInAsync("microsoft", ProviderTestApp.On("Microsoft", "TenantId=common"), microsoft);
        Assert.That((user, error), Is.EqualTo(((ProviderUser?)null, "failed")));
    }

    [TestCase("OktaDomain=https://example.okta.com", "https://example.okta.com")]
    [TestCase("OktaDomain=https://example.okta.com/", "https://example.okta.com")]
    [TestCase("OktaDomain=https://example.okta.com;IssuerUrl=https://example.okta.com/oauth2/default", "https://example.okta.com/oauth2/default")]
    public async Task Okta_tells_the_rest_at_another_address(string settings, string issuer)
    {
        using var okta = new StandInProvider { Issuer = issuer };
        okta.UserInfo["email"] = "ada@example.com";
        okta.UserInfo["email_verified"] = true;
        okta.UserInfo["name"] = "Ada Lovelace";
        okta.UserInfo["preferred_username"] = "ada.l@example.com";
        var (user, _, asked) = await signInAsync("okta", ProviderTestApp.On("Okta", settings), okta);
        Assert.Multiple(() =>
        {
            Assert.That(user, Is.EqualTo(new ProviderUser("okta", issuer, "ada-1", "ada.l", "Ada Lovelace", "ada@example.com", true)));
            Assert.That(asked[0], Is.EqualTo($"{issuer}/.well-known/openid-configuration"));
        });
    }

    [TestCase(false)]
    [TestCase(null)]
    public async Task Okta_can_have_addresses_that_nobody_confirmed(bool? verified)
    {
        using var okta = new StandInProvider { Issuer = "https://example.okta.com" };
        okta.UserInfo["email"] = "ada@example.com";
        if (verified is { } known)
            okta.UserInfo["email_verified"] = known;
        okta.UserInfo["preferred_username"] = "ada";
        var (user, _, _) = await signInAsync("okta", ProviderTestApp.On("Okta", "OktaDomain=https://example.okta.com"), okta);
        Assert.That((user?.UserName, user?.Email, user?.IsEmailConfirmed), Is.EqualTo(("ada", "ada@example.com", false)));
    }

    [Test]
    public async Task Okta_cannot_tell_about_somebody_else()
    {
        using var okta = new StandInProvider { Issuer = "https://example.okta.com" };
        okta.UserInfo["sub"] = "grace-1";
        var (user, error, _) = await signInAsync("okta", ProviderTestApp.On("Okta", "OktaDomain=https://example.okta.com"), okta);
        Assert.That((user, error), Is.EqualTo(((ProviderUser?)null, "failed")));
    }

    private static StandInProvider microsoftFor(string setting, string tenant)
    {
        const string address = "https://login.microsoftonline.com/{tenantid}/v2.0";
        var microsoft = new StandInProvider
        {
            Issuer = setting is "common" or "organizations" ? address : address.Replace("{tenantid}", Tenant, StringComparison.Ordinal)
        };
        set(microsoft, ("iss", address.Replace("{tenantid}", tenant, StringComparison.Ordinal)), ("tid", tenant), ("oid", Person));
        return microsoft;
    }

    private static void set(StandInProvider provider, params (string Name, object? Value)[] claims)
    {
        foreach (var (name, value) in claims)
            if (value == null)
                provider.Token.Remove(name);
            else
                provider.Token[name] = value;
    }

    /// <param name="name">The provider in the address.</param>
    /// <param name="settings">The settings that switch it on.</param>
    /// <param name="provider">The stand-in.</param>
    /// <param name="line">What the log has to say.</param>
    private static async Task<(ProviderUser? User, string? Error, string[] Asked)> signInAsync(string name, string settings, StandInProvider provider,
        string line = "")
    {
        await using var app = await ProviderTestApp.StartAsync(settings, provider);
        using var browser = app.OpenBrowser();
        var back = await browser.OpenAsync(provider.SignIn(await browser.OpenAsync($"/api/account/login/{name}")));
        Assert.That(app.Log.Text, Does.Contain(line));
        return (app.Accounts.User, QueryHelpers.ParseQuery(back.Query).GetValueOrDefault("error"), provider.Asked);
    }
}
