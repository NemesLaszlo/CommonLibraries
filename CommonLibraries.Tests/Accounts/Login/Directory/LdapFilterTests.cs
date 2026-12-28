using CommonLibraries.Accounts.Services.Login.Directory;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

public class LdapFilterTests
{
    [TestCase("ada", "ada")]
    [TestCase("josé", "josé")]
    [TestCase("*", "\\2a")]
    [TestCase("a(b)\\c/", "a\\28b\\29\\5cc\\2f")]
    [TestCase("x)(uid=*", "x\\29\\28uid=\\2a")]
    [TestCase("a\0b\n", "a\\00b\\0a")]
    public void Special_characters_match_literally(string value, string expected) =>
        Assert.That(LdapFilter.IsEqual("uid", value), Is.EqualTo($"(uid={expected})"));

    [Test]
    public void Bytes_are_written_one_by_one() =>
        Assert.That(LdapFilter.IsEqual("objectGUID", [0, 42, 255]), Is.EqualTo("(objectGUID=\\00\\2a\\ff)"));
}
