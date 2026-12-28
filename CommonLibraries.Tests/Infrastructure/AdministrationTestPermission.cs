namespace CommonLibraries.Tests.Infrastructure;

#pragma warning disable CA1711 // The suffix is from permissions of the .NET Framework, which do not exist here.
/// <summary>
/// The permissions of an application with the administration, and two of its own: a moderator sees nothing of it, a shop manager
/// two of its pages.
/// </summary>
public enum AdministrationTestPermission
{
    Public,
    Moderator,
    ShopManager,
    UserReader,
    UserAdmin,
    AuditReader,
    ErrorAuditReader,
    LogFilesReader,
    StatusReader,
    SuperAdmin
}
#pragma warning restore CA1711
