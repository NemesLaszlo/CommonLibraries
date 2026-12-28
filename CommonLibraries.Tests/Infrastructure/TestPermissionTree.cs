namespace CommonLibraries.Tests.Infrastructure;

public static class TestPermissionTree
{
    public static readonly Dictionary<TestPermission, TestPermission[]> Tree = new()
    {
        [TestPermission.Public] = [],
        [TestPermission.StockAdmin] = [TestPermission.StockReader, TestPermission.AuditReader],
        [TestPermission.StockReader] = [TestPermission.Public],
        [TestPermission.UserReader] = [TestPermission.Public],
        [TestPermission.UserAdmin] = [TestPermission.UserReader],
        [TestPermission.AuditReader] = [TestPermission.Public]
    };
}
