using CommonLibraries.Accounts.Authorization;
using CommonLibraries.Tests.Infrastructure;

namespace CommonLibraries.Tests.Accounts.Authorization;

public class AppPermissionsTests
{
    private enum WithoutUserAdmin { Public, UserReader, SuperAdmin }

#pragma warning disable CA1069 // The mistake that the test is about.
    private enum WithSameNumber { Public, UserReader, UserAdmin, StockReader = 2, SuperAdmin }
#pragma warning restore CA1069

    private enum WithSameName { Public, UserReader, UserAdmin, Stock, STOCK, SuperAdmin }

    private enum WithLongName
    {
        Public, UserReader, UserAdmin, SuperAdmin,
        AbcdefghijklmnopqrstuvwxyzAbcdefghijklmnopqrstuvwxyzAbcdefghijklmnopqrstuvwxyzAbcdefghijklmnopqrstuvw
    }

    [TestCase(TestPermission.Public, "")]
    [TestCase(TestPermission.StockAdmin, "Public StockReader AuditReader")]
    [TestCase(TestPermission.UserAdmin, "Public UserReader")]
    [TestCase(TestPermission.SuperAdmin, "Public StockAdmin StockReader UserReader UserAdmin AuditReader")]
    public void A_permission_includes_others_through_any_number_of_steps(TestPermission permission, string included) =>
        Assert.That(string.Join(' ', AppPermissions.Of(TestPermissionTree.Tree).IncludedIn(permission.ToString())), Is.EqualTo(included));

    [Test]
    public void Two_ways_to_the_same_permission_are_no_circle()
    {
        var tree = treeWith(TestPermission.UserAdmin, TestPermission.UserReader, TestPermission.StockAdmin, TestPermission.StockReader);
        Assert.That(AppPermissions.Of(tree).IncludedIn("UserAdmin"),
            Is.EqualTo(new[] { "Public", "StockAdmin", "StockReader", "UserReader", "AuditReader" }));
    }

    [Test]
    public void Circles_stop_the_start_and_only_their_members_are_named()
    {
        var tree = treeWith(TestPermission.StockReader, TestPermission.AuditReader);
        tree[TestPermission.AuditReader] = [TestPermission.StockAdmin];
        tree[TestPermission.UserAdmin] = [TestPermission.StockAdmin];
        Assert.That(() => AppPermissions.Of(tree), Throws.ArgumentException.With.Message.EqualTo(
            "Permissions include each other in a circle: StockAdmin, StockReader, AuditReader. Take one of them out of the list of another."));
        Assert.That(() => AppPermissions.Of(treeWith(TestPermission.UserReader, TestPermission.UserReader)),
            Throws.ArgumentException.With.Message.StartsWith("Permissions include each other in a circle: UserReader."));
    }

    [TestCase(TestPermission.SuperAdmin, TestPermission.Public, "The tree of permissions has a line for SuperAdmin.")]
    [TestCase(TestPermission.StockReader, TestPermission.SuperAdmin, "The permission StockReader includes SuperAdmin")]
    [TestCase(TestPermission.Public, TestPermission.StockReader, "The permission Public includes others")]
    [TestCase(TestPermission.StockReader, (TestPermission)77, "The tree of permissions has 77, which the enum does not have.")]
    [TestCase((TestPermission)77, TestPermission.Public, "The tree of permissions has 77, which the enum does not have.")]
    public void Mistakes_in_the_tree_stop_the_start_with_a_sentence(TestPermission permission, TestPermission included, string sentence) =>
        Assert.That(() => AppPermissions.Of(treeWith(permission, included)), Throws.ArgumentException.With.Message.StartsWith(sentence));

    [Test]
    public void Every_permission_needs_a_line()
    {
        var tree = treeWith(TestPermission.Public);
        tree.Remove(TestPermission.StockReader);
        tree.Remove(TestPermission.UserReader);
        Assert.That(() => AppPermissions.Of(tree), Throws.ArgumentException.With.Message.EqualTo(
            "The tree of permissions has no line for StockReader. Add one; the list is empty when it includes no other. " +
            "The tree of permissions has no line for UserReader. Add one; the list is empty when it includes no other."));
    }

    [Test]
    public void An_enum_that_cannot_be_used_stops_the_start_with_a_sentence()
    {
        Assert.That(messageOf<WithoutUserAdmin>(), Is.EqualTo(
            "The permission UserAdmin is missing. The library needs it: add it to the enum and to the tree of permissions."));
        Assert.That(messageOf<WithSameNumber>(), Does.StartWith("Two permissions of WithSameNumber have the same number"));
        Assert.That(messageOf<WithSameName>(), Does.StartWith("The permissions Stock and STOCK differ only in upper and lower case"));
        Assert.That(messageOf<WithLongName>(), Does.EndWith("is longer than 100 characters."));
    }

    // The enum is checked before the tree.
    private static string? messageOf<TPermission>() where TPermission : struct, Enum =>
        Assert.Throws<ArgumentException>(() => AppPermissions.Of(new Dictionary<TPermission, TPermission[]>()))?.Message;

    private static Dictionary<TestPermission, TestPermission[]> treeWith(TestPermission permission, params TestPermission[] included) =>
        new(TestPermissionTree.Tree) { [permission] = included };
}
