using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Matching;

namespace CommonLibraries.Accounts.Requests;

/// <summary>
/// Applies <see cref="RequireSameOriginAttribute"/>. It is part of routing, so it works for controllers and all other endpoints
/// alike: before routing the endpoint is not known yet, and MVC filters run for controllers only.
/// </summary>
internal sealed class SameOriginPolicy(OriginCheck check) : MatcherPolicy, IEndpointSelectorPolicy
{
    private readonly Endpoint _refusal = new(check.RefuseAsync, EndpointMetadataCollection.Empty, "Refuses a request from another site");

    public override int Order => 0;

    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints) => endpoints.Any(isMarked);

    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        if (OriginCheck.IsReading(httpContext.Request) || check.IsAllowed(httpContext.Request))
            return Task.CompletedTask;
        for (var i = 0; i < candidates.Count; i++)
            if (candidates.IsValidCandidate(i) && isMarked(candidates[i].Endpoint))
                candidates.ReplaceEndpoint(i, _refusal, candidates[i].Values);
        return Task.CompletedTask;
    }

    private static bool isMarked(Endpoint endpoint) => endpoint.Metadata.GetMetadata<RequireSameOriginAttribute>() != null;
}
