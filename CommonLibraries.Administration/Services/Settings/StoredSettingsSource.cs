using Microsoft.Extensions.Configuration;

namespace CommonLibraries.Administration.Services.Settings;

/// <summary>
/// The saved settings as a part of the configuration of the application, so that it reads them like all others. It is added last, and
/// the last source wins. Source and provider are one object, because the configuration makes all providers anew when somebody changes
/// its sources, and the values have to stay.
/// </summary>
internal sealed class StoredSettingsSource : ConfigurationProvider, IConfigurationSource
{
    private readonly IConfigurationManager _configuration;

    public StoredSettingsSource(IConfigurationManager configuration)
    {
        _configuration = configuration;
        Others = new ConfigurationRoot([new OtherSources(configuration, this)]);
    }

    /// <summary>The settings as they are without the saved ones: those of the file, the environment and other sources.</summary>
    public IConfiguration Others { get; }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    /// <summary>Lets the saved settings win from now on.</summary>
    public void Join() => _configuration.Add(this);

    /// <summary>Replaces the values, and tells everybody who reads settings with <c>IOptionsMonitor</c>.</summary>
    /// <exception cref="AggregateException">Code that listens to changes failed. The values count all the same.</exception>
    public void Replace(IReadOnlyDictionary<string, string> values)
    {
        Data = values.ToDictionary(v => v.Key, string? (v) => v.Value, StringComparer.OrdinalIgnoreCase);
        OnReload();
    }
}
