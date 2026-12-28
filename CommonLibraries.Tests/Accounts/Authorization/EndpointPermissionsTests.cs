using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts.Authorization;

public class EndpointPermissionsTests
{
    // What each endpoint needs. "everybody": also somebody who is not signed in.
    private const string Expected = """
        DELETE api/account/logins/{provider}: signed in
        DELETE api/account/me: signed in
        DELETE api/account/sessions/{id:guid}: signed in
        DELETE api/account/sessions: signed in
        DELETE api/account/users/{id:guid}: UserReader UserAdmin
        GET api/account/callback/{provider}: everybody
        GET api/account/login/windows: everybody
        GET api/account/login/{provider}: everybody
        GET api/account/logins: signed in
        GET api/account/me: signed in
        GET api/account/methods: everybody
        GET api/account/permissions: UserReader
        GET api/account/sessions: signed in
        GET api/account/users: UserReader
        POST api/account/email/confirm: everybody
        POST api/account/email/resend: everybody
        POST api/account/login/directory: everybody
        POST api/account/login: everybody
        POST api/account/logins/{provider}: signed in
        POST api/account/logout: signed in
        POST api/account/password/forgot: everybody
        POST api/account/password/reset: everybody
        POST api/account/register: everybody
        POST api/account/setup: everybody
        POST api/account/users/{id:guid}/reset-link: UserReader UserAdmin
        PUT api/account/email: signed in
        PUT api/account/password: signed in
        PUT api/account/profile: signed in
        PUT api/account/users/{id:guid}/disabled: UserReader UserAdmin
        PUT api/account/users/{id:guid}/permissions: UserReader SuperAdmin
        """;

    private RouteEndpoint[] _endpoints = null!;

    [OneTimeSetUp]
    public async Task ReadEndpoints()
    {
        await using var database = new AccountsDatabase();
        await using var app = await AccountsTestApp.StartAsync(database);
        _endpoints = [.. app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("api/account", StringComparison.Ordinal))];
    }

    [Test]
    public void No_endpoint_asks_for_less_than_it_should()
    {
        var found = _endpoints.Select(e => $"{e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single()} {e.RoutePattern.RawText}: {needOf(e)}")
            .Order(StringComparer.Ordinal);
        Assert.That(string.Join('\n', found), Is.EqualTo(Expected.ReplaceLineEndings("\n")));
    }

    [Test]
    public void No_endpoint_waits_for_the_fields_of_the_application() =>
        Assert.That(_endpoints.Where(e => needOf(e) != "everybody" && e.Metadata.GetMetadata<AllowIncompleteProfileAttribute>() == null), Is.Empty);

    private static string needOf(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() != null)
            return "everybody";
        var needs = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
        var policies = string.Join(' ', needs.Select(n => n.Policy).OfType<string>());
        return needs.Count == 0 ? "nothing" : policies.Length == 0 ? "signed in" : policies;
    }
}
