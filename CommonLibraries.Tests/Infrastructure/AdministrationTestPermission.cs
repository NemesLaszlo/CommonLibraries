namespace CommonLibraries.Tests.Infrastructure;

#pragma warning disable CA1711 // The suffix is from permissions of the .NET Framework, which do not exist here.
/// <summary>The permissions of an application with the administration, and one of its own that opens nothing there.</summary>
public enum AdministrationTestPermission
{
    Public,
    Moderator,
    UserReader,
    UserAdmin,
    AuditReader,
    ErrorAuditReader,
    LogFilesReader,
    StatusReader,
    SuperAdmin
}
#pragma warning restore CA1711
