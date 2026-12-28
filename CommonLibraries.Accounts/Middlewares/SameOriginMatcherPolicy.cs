using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.AspNetCore.SignalR;

namespace CommonLibraries.Accounts.Middlewares;

/// <summary>
/// Applies <see cref="RequireSameOriginAttribute"/>, and protects the SignalR hubs, wherever the application has put them. It is
/// part of routing, so it works for controllers and all other endpoints alike: before routing the endpoint is not known yet, and
/// MVC filters run for controllers only.
/// </summary>
internal sealed class SameOriginMatcherPolicy(OriginCheck check) : MatcherPolicy, IEndpointSelectorPolicy
{
    private readonly Endpoint _refusal = new(check.RefuseAsync, EndpointMetadataCollection.Empty, "Refuses a request from another site");

    public override int Order => 0;

    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) => endpoints.Any(e => isMarked(e) || isHub(e));

    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        for (var i = 0; i < candidates.Count; i++)
            if (candidates.IsValidCandidate(i) && isRefused(httpContext.Request, candidates[i].Endpoint))
                candidates.ReplaceEndpoint(i, _refusal, candidates[i].Values);
        return Task.CompletedTask;
    }

    private bool isRefused(HttpRequest request, Endpoint endpoint) =>
        (isMarked(endpoint) && !OriginCheck.IsReading(request) && !check.IsAllowed(request)) || (isHub(endpoint) && !check.IsAllowedForHub(request));

    private static bool isMarked(Endpoint endpoint) => endpoint.Metadata.GetMetadata<RequireSameOriginAttribute>() != null;

    private static bool isHub(Endpoint endpoint) => endpoint.Metadata.GetMetadata<HubMetadata>() != null;
}
