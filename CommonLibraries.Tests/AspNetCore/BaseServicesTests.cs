using System.Reflection;
using CommonLibraries.AspNetCore.Services.LifeTimeEvents;
using CommonLibraries.AspNetCore.Services.ViewRender;
using CommonLibraries.AspNetCore.Swagger;
using CommonLibraries.Core.Services.Request;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Tests.AspNetCore;

public class BaseServicesTests
{
    [CustomSwaggerDocument("partners")]
    private sealed class PartnerController
    {
    }

    [Test]
    public async Task The_request_id_is_that_of_the_request()
    {
        await using var app = await TestApp.StartAsync(b => b.Services.Common().AddBaseServices(),
            a => a.MapGet("/", (HttpContext http, IRequestIdService id) => $"{http.TraceIdentifier == id.RequestId}"));
        using var client = app.GetTestClient();
        Assert.That(await client.GetStringAsync("/"), Is.EqualTo("True"));
    }

    [Test]
    public void Outside_a_request_the_id_stays_the_same()
    {
        var service = new RequestIdService(new HttpContextAccessor());
        var id = service.RequestId;
        Assert.That(id, Is.Not.Empty);
        Assert.That(service.RequestId, Is.EqualTo(id));
        Assert.That(new RequestIdService(new HttpContextAccessor()).RequestId, Is.Not.EqualTo(id));
    }

    [Test]
    public async Task Lifetime_events_run_in_order()
    {
        var events = new List<string>();
        var app = await TestApp.StartAsync(b => b.Services.Common().AddBaseServices(), a =>
        {
            var lifetime = a.Services.GetRequiredService<ILifeTimeEvents>();
            lifetime.OnStarted = _ => events.Add("started");
            lifetime.OnStopping = _ => events.Add("stopping");
            lifetime.OnStopped = _ => events.Add("stopped");
        });
        await app.StopAsync();
        await app.DisposeAsync();
        Assert.That(events, Is.EqualTo(["started", "stopping", "stopped"]));
    }

    [Test]
    public async Task A_missing_view_is_an_error()
    {
        await using var app = await TestApp.StartAsync(b =>
        {
            b.Services.AddControllersWithViews();
            b.Services.Common().AddBaseServices();
        }, _ => { });
        var views = app.Services.GetRequiredService<IViewRenderService>();
        Assert.That(async () => await views.RenderView("Nothing", new object()), Throws.InvalidOperationException.With.Message.Contains("Nothing"));
    }

    // In Development, ASP.NET Core checks at the start that every service can be made.
    [Test]
    public async Task An_application_without_views_starts_and_hears_what_it_needs_for_one()
    {
        await using var app = await TestApp.StartAsync(b =>
        {
            b.Services.AddControllers();
            b.Services.Common().AddBaseServices();
        }, _ => { }, new WebApplicationOptions { EnvironmentName = "Development" });
        var views = app.Services.GetRequiredService<IViewRenderService>();
        Assert.That(async () => await views.RenderView("Mail", new object()),
            Throws.InvalidOperationException.With.Message.Contains("AddControllersWithViews"));
    }

    [Test]
    public void Controllers_are_sorted_into_documents()
    {
        var convention = new SwaggerDocumentConvention("main");
        string? groupOf(Type type)
        {
            var controller = new ControllerModel(type.GetTypeInfo(), type.GetCustomAttributes().ToArray());
            convention.Apply(controller);
            return controller.ApiExplorer.GroupName;
        }
        Assert.That(groupOf(typeof(PartnerController)), Is.EqualTo("partners"));
        Assert.That(groupOf(typeof(FiltersController)), Is.EqualTo("main"));
    }
}
