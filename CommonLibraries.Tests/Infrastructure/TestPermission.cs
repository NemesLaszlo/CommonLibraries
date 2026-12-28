namespace CommonLibraries.Tests.Infrastructure;

#pragma warning disable CA1711 // The suffix is from permissions of the .NET Framework, which do not exist here.
/// <summary>The permissions of an application that has two of its own.</summary>
public enum TestPermission
{
    Public,
    StockAdmin,
    StockReader,
    UserReader,
    UserAdmin,
    AuditReader,
    SuperAdmin
}
#pragma warning restore CA1711
