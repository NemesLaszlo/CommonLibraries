using System.Net;
using CommonLibraries.Accounts;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Accounts;

/// <summary>The own fields of the application under test.</summary>
public class NewMember
{
    public string City { get; set; } = "";
}

public class TestMailServer
{
    public bool IsSet { get; set; }
}

/// <summary>Sends nothing, and says what the test wants.</summary>
public class TestMessages(TestMailServer server) : IAccountMessages
{
    public bool CanSend => server.IsSet;

    public Task SendConfirmEmailAsync(AccountMessage message, CancellationToken cancelToken) => Task.CompletedTask;

    public Task SendResetPasswordAsync(AccountMessage message, CancellationToken cancelToken) => Task.CompletedTask;
}

/// <summary>Starts an application with accounts in memory.</summary>
internal static class AccountsTestApp
{
    public static AccountsBuilder<TestError, NewMember> UseTestDefaults(this AccountsBuilder<TestError, NewMember> accounts) => accounts
        .MapErrors(error => error == AccountError.NotAllowed ? TestError.InvalidInput : TestError.General)
        .Roles("Member", "Admin");

    /// <param name="database">Holds the tables.</param>
    /// <param name="settings">Settings, without <c>LoginSettings:</c> in front.</param>
    /// <param name="sender">The address that requests come from; none when null.</param>
    /// <param name="mail">Whether the application can send emails; null for an application without them.</param>
    /// <param name="environment">The environment.</param>
    /// <param name="log">Receives the log.</param>
    public static Task<WebApplication> StartAsync(AccountsDatabase database, Dictionary<string, string?>? settings = null, string? sender = null,
        TestMailServer? mail = null, string environment = "Production", TestLog? log = null) =>
        TestApp.StartAsync(builder =>
        {
            builder.Configuration.AddInMemoryCollection((settings ?? []).ToDictionary(s => $"LoginSettings:{s.Key}", s => s.Value));
            builder.AddTestControllers();
            // In Development, ASP.NET Core checks at the start that every service can be made, and one of the base services needs views.
            builder.Services.AddControllersWithViews();
            builder.Services.AddDbContext<AccountsTestDbContext>(o => AccountsTestDbContext.Configure(o, database.Engine, database.ConnectionString));
            builder.Services.Common().Accounts.Add<TestError, AccountsTestDbContext, NewMember>(builder.Configuration, accounts =>
            {
                accounts.UseTestDefaults();
                if (mail == null)
                    return;
                builder.Services.AddSingleton(mail);
                accounts.SendMessagesWith<TestMessages>();
            });
        }, app =>
        {
            app.Use((context, next) =>
            {
                context.Connection.RemoteIpAddress = sender == null ? null : IPAddress.Parse(sender);
                return next(context);
            });
            app.UseAccounts();
            app.UseRouting();
            app.MapControllers();
            app.MapGet("/seen", (HttpContext context) => $"{context.Connection.RemoteIpAddress} {context.Request.Scheme} {context.Request.Host} " +
                context.RequestServices.GetRequiredService<PublicAddress>().Of(context.Request));
        }, new WebApplicationOptions { EnvironmentName = environment }, log);
}
