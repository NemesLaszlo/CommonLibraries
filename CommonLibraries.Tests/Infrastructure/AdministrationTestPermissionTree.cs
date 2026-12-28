namespace CommonLibraries.Tests.Infrastructure;

public static class AdministrationTestPermissionTree
{
    public static readonly Dictionary<AdministrationTestPermission, AdministrationTestPermission[]> Tree = new()
    {
        [AdministrationTestPermission.Public] = [],
        [AdministrationTestPermission.Moderator] = [AdministrationTestPermission.Public],
        [AdministrationTestPermission.ShopManager] = [AdministrationTestPermission.AuditReader, AdministrationTestPermission.StatusReader],
        [AdministrationTestPermission.UserReader] = [AdministrationTestPermission.Public],
        [AdministrationTestPermission.UserAdmin] = [AdministrationTestPermission.UserReader],
        [AdministrationTestPermission.AuditReader] = [AdministrationTestPermission.Public],
        [AdministrationTestPermission.ErrorAuditReader] = [AdministrationTestPermission.Public],
        [AdministrationTestPermission.LogFilesReader] = [AdministrationTestPermission.Public],
        [AdministrationTestPermission.StatusReader] = [AdministrationTestPermission.Public]
    };
}
