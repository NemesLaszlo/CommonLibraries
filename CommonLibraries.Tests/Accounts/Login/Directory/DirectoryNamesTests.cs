using System.DirectoryServices.Protocols;
using System.Runtime.CompilerServices;
using CommonLibraries.Accounts.Services.Login.Directory;
using CommonLibraries.Accounts.Settings;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

public class DirectoryNamesTests
{
    private const string Guid = "00112233-4455-6677-8899-aabbccddeeff";
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly DirectoryNames ActiveDirectory = namesOf(DirectoryType.ActiveDirectory);
    private static readonly DirectoryNames OpenLdap = namesOf(DirectoryType.OpenLdap);

    [Test]
    public void Each_type_has_its_usual_names() => Assert.Multiple(() =>
    {
        Assert.That(ActiveDirectory.ByUserName("a*"), Is.EqualTo("(&(&(objectCategory=person)(objectClass=user))(sAMAccountName=a\\2a))"));
        Assert.That(ActiveDirectory.ById(Guid),
            Does.EndWith("(objectGUID=\\33\\22\\11\\00\\55\\44\\77\\66\\88\\99\\aa\\bb\\cc\\dd\\ee\\ff))"));
        Assert.That(ActiveDirectory.ById("ada"), Is.Null, "an id from another kind of directory");
        Assert.That(OpenLdap.ByUserName("ada"), Is.EqualTo("(&(objectClass=person)(uid=ada))"));
        Assert.That(OpenLdap.ById(Guid), Is.EqualTo($"(&(objectClass=person)(entryUUID={Guid}))"));
        Assert.That(OpenLdap.GroupOf("cn=Ada (1)", "ada"), Is.EqualTo("(|(member=cn=Ada \\281\\29)(uniqueMember=cn=Ada \\281\\29)(memberUid=ada))"));
    });

    [Test]
    public void The_settings_can_replace_each_name()
    {
        var names = namesOf(DirectoryType.OpenLdap, new()
        {
            UserFilter = "(ou=staff)",
            UserName = "login",
            Id = "number",
            DisplayName = "title",
            Email = "address",
            Disabled = "nsAccountLock",
            GroupMember = " roleOccupant "
        });
        Assert.Multiple(() =>
        {
            Assert.That(names.OfPerson, Is.SupersetOf(new[] { "login", "number", "title", "address", "nsAccountLock" }));
            Assert.That(names.ByUserName("ada"), Is.EqualTo("(&(ou=staff)(login=ada))"));
            Assert.That(names.GroupOf("cn=Ada", "ada"), Is.EqualTo("(|(roleOccupant=cn=Ada))"));
        });
    }

    [Test]
    public void An_empty_name_is_the_usual_one() =>
        Assert.That(namesOf(DirectoryType.OpenLdap, new() { UserName = " ", GroupMember = "" }).ByUserName("ada"), Is.EqualTo(OpenLdap.ByUserName("ada")));

    [Test]
    public void The_id_is_a_text() => Assert.Multiple(() =>
    {
        Assert.That(ActiveDirectory.IdOf(entry(("objectGUID", new Guid(Guid).ToByteArray()))), Is.EqualTo(Guid));
        Assert.That(OpenLdap.IdOf(entry(("entryUUID", Guid))), Is.EqualTo(Guid));
        Assert.That(OpenLdap.IdOf(entry()), Is.Null);
    });

    [TestCase("512", null, false)]
    [TestCase("514", null, true)]
    [TestCase("66050", null, true)]
    [TestCase("512", "0", false)]
    [TestCase("512", "9223372036854775807", false)]
    [TestCase("512", "132000000000000000", true)]
    [TestCase("512", "139000000000000000", false)]
    public void Active_Directory_disables_with_a_flag_or_a_date(string flags, string? expires, bool disabled)
    {
        var person = expires == null ? entry(("userAccountControl", flags)) : entry(("userAccountControl", flags), ("accountExpires", expires));
        Assert.That(ActiveDirectory.IsDisabled(person, Now), Is.EqualTo(disabled));
    }

    [TestCase("pwdAccountLockedTime", "000001010000Z", true)]
    [TestCase("pwdAccountLockedTime", "20270102030000Z", false)]
    [TestCase("nsAccountLock", "true", true)]
    [TestCase("nsAccountLock", "FALSE", false)]
    public void Other_directories_disable_with_a_value(string attribute, string value, bool disabled) =>
        Assert.That(namesOf(DirectoryType.OpenLdap, new() { Disabled = attribute }).IsDisabled(entry((attribute, value)), Now), Is.EqualTo(disabled));

    [Test]
    public void What_the_service_account_may_not_read_is_named()
    {
        var id = ("objectGUID", (object)new byte[16]);
        Assert.Multiple(() =>
        {
            Assert.That(ActiveDirectory.MissingFrom(entry(id, ("userAccountControl", "512"))), Is.Null);
            Assert.That(ActiveDirectory.MissingFrom(entry(id)), Is.EqualTo("userAccountControl"));
            Assert.That(ActiveDirectory.MissingFrom(entry(("userAccountControl", "512"))), Is.EqualTo("objectGUID"));
            Assert.That(OpenLdap.MissingFrom(entry(("entryUUID", Guid))), Is.Null, "nobody has a lock there");
        });
    }

    private static DirectoryNames namesOf(DirectoryType type, DirectoryNameSettings? own = null) =>
        DirectoryNames.Of(new DirectoryLoginSettings { Type = type, Names = own ?? new() });

    private static SearchResultEntry entry(params (string Name, object Value)[] attributes)
    {
        var entry = createEntry("cn=Ada");
        foreach (var (name, value) in attributes)
            addAttribute(entry.Attributes, name, value is byte[] bytes ? new DirectoryAttribute(name, bytes) : new DirectoryAttribute(name, (string)value));
        return entry;
    }

    // Only the library itself can make an entry.
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    private static extern SearchResultEntry createEntry(string distinguishedName);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Add")]
    private static extern void addAttribute(SearchResultAttributeCollection attributes, string name, DirectoryAttribute value);
}
