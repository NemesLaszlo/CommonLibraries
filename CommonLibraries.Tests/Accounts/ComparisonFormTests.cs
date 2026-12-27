using CommonLibraries.Accounts.Database;

namespace CommonLibraries.Tests.Accounts;

public class ComparisonFormTests
{
    // These values are in databases. When this test fails, the code is wrong, not the test.
    [TestCase("ada", "fdee430d40bd57deeac186cd9790033d0f06f909a8806e7ce6e717ab7c7d5029")]
    [TestCase("  Ada ", "fdee430d40bd57deeac186cd9790033d0f06f909a8806e7ce6e717ab7c7d5029")]
    [TestCase("Jos\u00e9", "d994e1d001886fe5b45b1267bd1fa2b752ac50742579bd3dad7b2a2aa0ed6866")]
    [TestCase("JOSE\u0301", "d994e1d001886fe5b45b1267bd1fa2b752ac50742579bd3dad7b2a2aa0ed6866")]
    public void The_stored_form_never_changes(string text, string expected) => Assert.That(ComparisonForm.Of(text), Is.EqualTo(expected));

    [Test]
    public void The_stored_identity_never_changes() =>
        Assert.That(AccountLogin.IdentityKeyOf("google", "https://accounts.google.com", "123"), Is.EqualTo("19f9aef9a37655a6560ee53ca6d48bb4c6a42580546bc8da76e4485b6fa9ab57"));

    [Test]
    public void Parts_of_an_identity_do_not_flow_into_each_other() =>
        Assert.That(AccountLogin.IdentityKeyOf("a", "b", "cd"), Is.Not.EqualTo(AccountLogin.IdentityKeyOf("a", "bc", "d")));
}
