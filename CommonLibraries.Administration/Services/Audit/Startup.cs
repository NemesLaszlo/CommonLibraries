using CommonLibraries.Administration.Models.Audit;
using CommonLibraries.Administration.Services.Settings;
using CommonLibraries.Administration.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>Registers the audit.</summary>
internal static class AuditStartup
{
    public static void AddAudit(this IServiceCollection services, AuditKinds kinds, SettingFields fields)
    {
        kinds.Add<AdministrationAuditKind>();
        services.AddSingleton(kinds);
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditService, AuditService>();
        fields.Add<AuditSettings>(AuditSettings.Section, s => s.KeepFor);
    }
}
