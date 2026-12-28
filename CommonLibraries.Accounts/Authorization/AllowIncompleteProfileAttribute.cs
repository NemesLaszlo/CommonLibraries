namespace CommonLibraries.Accounts.Authorization;

/// <summary>
/// Lets users in whose profile is not complete yet, on an endpoint, a hub or a method of a hub. Other endpoints that need a
/// signed-in user answer them with 403 and the code for <see cref="AccountError.ProfileIncomplete"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowIncompleteProfileAttribute : Attribute;
