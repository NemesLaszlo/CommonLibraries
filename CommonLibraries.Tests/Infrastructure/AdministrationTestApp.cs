using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Starts an application with accounts and the administration in memory.</summary>
internal static class AdministrationTestApp
{
    public static TestError MapError(AdministrationError error) => error switch
    {
        AdministrationError.NotFound => TestError.NotFound,
        AdministrationError.ChangedMeanwhile => TestError.General,
        _ => TestError.InvalidInput
    };

    /// <param name="database">Holds the tables, which are made when they are missing.</param>
    /// <param name="settings">Settings with their full names.</param>
    /// <param name="administration">What the application adds to the administration.</param>
    /// <param name="builder">Other registrations, after those of the libraries.</param>
    /// <param name="use">Other endpoints and steps of the pipeline, after the controllers.</param>
    /// <param name="log">Receives the log.</param>
    /// <param name="environment">The environment.</param>
    /// <param name="initialize">False to forget <c>InitializeAdministrationAsync</c>.</param>
    public static Task<WebApplication> StartAsync(AdministrationDatabase database, Dictionary<string, string?>? settings = null,
        Action<AdministrationBuilder>? administration = null, Action<WebApplicationBuilder>? builder = null, Action<WebApplication>? use = null,
        TestLog? log = null, string environment = "Production", bool initialize = true) =>
        TestApp.StartAsync(app =>
        {
            // Many tests have old rows and files, which have to stay.
            app.Configuration.AddInMemoryCollection([KeyValuePair.Create("Administration:CleanUp:Enabled", (string?)"false")]);
            app.Configuration.AddInMemoryCollection(settings ?? []);
            app.AddTestControllers();
            // In Development, ASP.NET Core checks at the start that every service can be made, and one of the base services needs views.
            app.Services.AddControllersWithViews();
            app.Services.AddDbContext<AdministrationTestDbContext>(database.Configure);
            app.Services.Common().AddAccounts<TestError, AdministrationTestDbContext, AdministrationTestPermission>(app.Configuration, AccountsTestApp.Name,
                AccountsTestApp.MapError, AdministrationTestPermissionTree.Tree);
            app.Services.Common().AddAdministration<TestError, AdministrationTestDbContext>(app.Configuration, MapError, administration);
            builder?.Invoke(app);
        }, app =>
        {
            app.Common().UseAccounts();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            app.MapPost("/test/sign-in/{account:guid}", (Guid account, HttpContext context) =>
                context.RequestServices.GetRequiredService<ISessionService>().SignInAsync(context, account, null));
            use?.Invoke(app);
        }, new WebApplicationOptions { EnvironmentName = environment }, log, async app =>
        {
            await database.MigrateAsync();
            await app.Services.InitializeAccountsAsync();
            if (initialize)
                await app.Services.InitializeAdministrationAsync();
        });

    /// <summary>Signs a new account in that holds these permissions. Returns its session cookie.</summary>
    public static async Task<string> SignInWithAsync(this WebApplication app, AdministrationDatabase database, params string[] permissions) =>
        await app.SignInAsync((await database.AddAccountAsync($"user-{Guid.NewGuid():N}", permissions)).Id);
}
