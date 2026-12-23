using CommonLibraries.AspNetCore.Cors.Settings;
using Microsoft.AspNetCore.Http;

namespace CommonLibraries.AspNetCore.Cors;

/// <summary>Decides the CORS rules of the endpoints that carry an attribute.</summary>
public interface ICorsHandler
{
    /// <summary>The attribute that selects the endpoints.</summary>
    Type AttributeType { get; }

    /// <summary>The rules for this request.</summary>
    Task<CorsHeaders> Process(HttpContext context, CorsHeaders defaultSettings);
}

/// <summary>Base class of an <see cref="ICorsHandler"/>.</summary>
/// <typeparam name="TAttribute">
/// The attribute that selects the endpoints. It should implement <c>Microsoft.AspNetCore.Cors.Infrastructure.ICorsMetadata</c>
/// (an empty interface): only then does ASP.NET Core find the endpoint for a preflight request too.
/// </typeparam>
public abstract class CorsHandler<TAttribute> : ICorsHandler where TAttribute : Attribute
{
    /// <inheritdoc />
    public Type AttributeType => typeof(TAttribute);

    /// <inheritdoc />
    public abstract Task<CorsHeaders> Process(HttpContext context, CorsHeaders defaultSettings);
}
