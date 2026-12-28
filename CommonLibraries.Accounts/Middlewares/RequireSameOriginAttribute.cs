namespace CommonLibraries.Accounts.Middlewares;

/// <summary>
/// Refuses requests from the pages of other sites also without the session cookie, for example on the basket of a guest. GET, HEAD
/// and OPTIONS are not checked: a WebSocket or an event stream of your own, without SignalR, has to look at the header <c>Origin</c>
/// itself. The hubs of SignalR are checked without this attribute. For an endpoint without a controller:
/// <c>.WithMetadata(new RequireSameOriginAttribute())</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireSameOriginAttribute : Attribute;
