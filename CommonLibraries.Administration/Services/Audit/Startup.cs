using CommonLibraries.Accounts.Services.Accounts;
using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>Registers the audit.</summary>
internal static class AuditStartupExtensions
{
    public static void AddAudit(this IServiceCollection services, AuditKinds kinds, SettingFields fields)
    {
        kinds.Add<AdministrationAuditKind>();
        services.AddSingleton(kinds);
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuditQueryService, AuditQueryService>();
        services.AddScoped<IAccountEvents, AccountAudit>();
        services.AddHostedService<ApplicationAudit>();
        fields.Add<AuditSettings>(AuditSettings.Section, s => s.KeepFor);
    }
}
