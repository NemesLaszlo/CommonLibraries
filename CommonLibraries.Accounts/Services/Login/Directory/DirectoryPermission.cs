using CommonLibraries.Accounts.Models.Accounts;

namespace CommonLibraries.Accounts.Services.Login.Directory;

/// <summary>A permission, and whether the settings or a group gave it.</summary>
internal sealed record DirectoryPermission(string Permission, AccountPermissionSource Source);
