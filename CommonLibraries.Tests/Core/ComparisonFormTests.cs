namespace CommonLibraries.Tests.Core;

public class ComparisonFormTests
{
    // These values are in databases. When this test fails, the code is wrong, not the test.
    [TestCase("ada", "fdee430d40bd57deeac186cd9790033d0f06f909a8806e7ce6e717ab7c7d5029")]
    [TestCase("  Ada ", "fdee430d40bd57deeac186cd9790033d0f06f909a8806e7ce6e717ab7c7d5029")]
    [TestCase("Jos\u00e9", "d994e1d001886fe5b45b1267bd1fa2b752ac50742579bd3dad7b2a2aa0ed6866")]
    [TestCase("JOSE\u0301", "d994e1d001886fe5b45b1267bd1fa2b752ac50742579bd3dad7b2a2aa0ed6866")]
    [TestCase("\u01f0", "9ec0c487e469e80e7bfacc64b889adc03dc9b2213890aa147b3dd4c7b6536b16")]
    [TestCase("J\u030c", "9ec0c487e469e80e7bfacc64b889adc03dc9b2213890aa147b3dd4c7b6536b16", Description = "This capital letter is two characters, the small one is one.")]
    public void The_stored_form_never_changes(string text, string expected) => Assert.That(ComparisonForm.Of(text), Is.EqualTo(expected));

    [Test]
    public void Text_that_is_not_valid_is_refused() => Assert.That(() => ComparisonForm.Of("ada\ud800"), Throws.ArgumentException);
}
