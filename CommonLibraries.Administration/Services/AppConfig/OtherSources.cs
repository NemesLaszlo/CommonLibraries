using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace CommonLibraries.Administration.Services.AppConfig;

/// <summary>
/// The configuration of the application without one of its providers. It asks the others each time, so a changed file is seen. Building
/// a second configuration of the same sources would read all files again.
/// </summary>
internal sealed class OtherSources(IConfigurationManager configuration, IConfigurationProvider without) : IConfigurationProvider
{
    // The manager is its own root, and Build returns it.
    private IEnumerable<IConfigurationProvider> others => configuration.Build().Providers.Where(p => p != without);

    public bool TryGet(string key, out string? value)
    {
        // The last one that has it wins.
        foreach (var provider in others.Reverse())
            if (provider.TryGet(key, out value))
                return true;
        value = null;
        return false;
    }

    public IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath) =>
        others.Aggregate(earlierKeys, (keys, provider) => provider.GetChildKeys(keys, parentPath));

    public void Set(string key, string? value) => throw new NotSupportedException();

    public void Load()
    {
    }

    public IChangeToken GetReloadToken() => new CancellationChangeToken(CancellationToken.None);
}
