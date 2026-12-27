namespace CommonLibraries.Accounts;

/// <summary>
/// Refuses requests from the pages of other sites also without the session cookie, for example on the basket of a guest. GET, HEAD
/// and OPTIONS are not checked: a WebSocket or an event stream of your own, without SignalR, has to look at the header <c>Origin</c>
/// itself. The hubs of SignalR are checked without this attribute. For an endpoint without a controller:
/// <c>.WithMetadata(new RequireSameOriginAttribute())</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireSameOriginAttribute : Attribute;

/// <summary>
/// Lets users in whose profile is not complete yet, on an endpoint, a hub or a method of a hub. Other endpoints that need a
/// signed-in user answer them with 403 and the code for <see cref="AccountError.ProfileIncomplete"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowIncompleteProfileAttribute : Attribute;
