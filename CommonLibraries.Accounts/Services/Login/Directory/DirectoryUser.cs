namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>Somebody in the directory.</summary>
/// <param name="Id">Never changes, also when the name does.</param>
/// <param name="UserName">The login name as the directory writes it.</param>
/// <param name="DisplayName">The name to show, if there is one.</param>
/// <param name="Email">The email address, if there is one.</param>
/// <param name="Permissions">What follows from <c>AdminUsers</c> and <c>PermissionGroups</c>.</param>
internal sealed record DirectoryUser(string Id, string UserName, string? DisplayName, string? Email, IReadOnlyList<DirectoryPermission> Permissions);
