using System.Linq.Expressions;
using CommonLibraries.Administration.Services.AppConfig;
using CommonLibraries.Administration.Services.AppConfig.Logo;
using CommonLibraries.Administration.Services.Audit;
using CommonLibraries.Administration.Services.Status;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Administration;

/// <summary>What an application adds to the administration.</summary>
public class AdministrationBuilder
{
    private readonly IServiceCollection _services;
    private readonly AuditKinds _kinds;
    private readonly SettingFields _fields;

    internal AdministrationBuilder(IServiceCollection services, AuditKinds kinds, SettingFields fields) =>
        (_services, _kinds, _fields) = (services, kinds, fields);

    /// <summary>
    /// Adds the application's own kinds of audit entries. The name of the value is stored, so never rename one, and give it a name that
    /// no other kind has.
    /// </summary>
    /// <exception cref="ArgumentException">A name is taken or longer than 100 characters.</exception>
    public AdministrationBuilder AddAuditKinds<TKind>() where TKind : struct, Enum
    {
        _kinds.Add<TKind>();
        return this;
    }

    /// <summary>
    /// Puts settings of the application on the app configuration page. The library binds the class to its section, so the application does
    /// not. Read it with <c>IOptionsMonitor</c>: <c>IOptions</c> never follows a change. What the class says with <c>[Range]</c>,
    /// <c>[MaxLength]</c>, <see cref="Settings.WebLinkAttribute"/> and other attributes, or with <c>IValidatableObject</c>, counts for
    /// the settings file and the page alike.
    /// </summary>
    /// <typeparam name="TSettings">The settings class.</typeparam>
    /// <param name="section">Its section, such as <c>PhotoSettings</c>.</param>
    /// <param name="fields">
    /// The settings that administrators change, such as <c>s => s.PerMember</c>: bool, int, long, decimal, string, TimeSpan or an enum.
    /// The others stay in the file.
    /// </param>
    /// <exception cref="ArgumentException">A setting cannot be on the page; the message says why.</exception>
    public AdministrationBuilder AddSettings<TSettings>(string section, params Expression<Func<TSettings, object?>>[] fields)
        where TSettings : class, new()
    {
        _fields.AddOfApplication(section, fields);
        return this;
    }

    /// <summary>Adds lines of the application to the status page.</summary>
    public AdministrationBuilder AddStatus<TSource>() where TSource : class, IStatusSource
    {
        _services.AddScoped<IStatusSource, TSource>();
        return this;
    }

    /// <summary>
    /// Lets administrators upload a logo, and names the store of the application that keeps the file. Without this call, the app
    /// configuration page has no logo.
    /// </summary>
    public AdministrationBuilder StoreLogoWith<TStore>() where TStore : class, ILogoStore
    {
        _fields.HasLogo = true;
        _services.AddScoped<ILogoStore, TStore>();
        return this;
    }
}
