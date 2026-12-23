using CommonLibraries.AspNetCore.Cache;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries;

public partial class CommonServicesBuilder
{
    /// <summary>Registers an <see cref="ICache"/>. <c>CommonLibraries.Caching</c> adds Redis and databases to the choice.</summary>
    public CacheServicesBuilder Cache => new(services);
}

/// <summary>Registers one <see cref="ICache"/>.</summary>
public class CacheServicesBuilder
{
    internal CacheServicesBuilder(IServiceCollection services) => Services = services;

    /// <summary>The services of the application, for extension methods that add other caches.</summary>
    public IServiceCollection Services { get; }

    /// <summary>Keeps values in the memory of this process.</summary>
    /// <param name="approxMaxByteSize">
    /// The most memory the values may take, roughly. The limit then holds for the application's whole <c>IMemoryCache</c>, and
    /// everything else stored there needs a size too.
    /// </param>
    public void AddMemoryCache(long? approxMaxByteSize = null)
    {
        Services.AddMemoryCache(options => options.SizeLimit = approxMaxByteSize ?? options.SizeLimit);
        Services.AddTransient<ICache, InMemoryCache>();
    }

    /// <summary>Stores nothing, for example to look for an error.</summary>
    public void AddNoCache() => Services.AddTransient<ICache, NoCache>();
}
