using CommonLibraries.Core.Validation;

namespace CommonLibraries.Tests.Core;

public class PlainTextTests
{
    [TestCase(null, true, true)]
    [TestCase("", true, true)]
    [TestCase("Tűzijáték 🎆", true, true)]
    [TestCase("two\nlines", false, true)]
    [TestCase("two\r\nlines", false, true)]
    [TestCase("a\ttab", false, true)]
    [TestCase("a\0b", false, false)]
    [TestCase("a\u001bb", false, false)]
    [TestCase("a\u0085b", false, false)]
    public void Characters_that_nobody_sees_are_refused(string? text, bool inOneLine, bool inSeveralLines)
    {
        Assert.That(new PlainTextAttribute().IsValid(text), Is.EqualTo(inOneLine));
        Assert.That(new PlainTextAttribute { AllowLines = true }.IsValid(text), Is.EqualTo(inSeveralLines));
    }

    [Test]
    public void The_message_names_the_field() =>
        Assert.That(new PlainTextAttribute().FormatErrorMessage("Title"), Is.EqualTo("The field Title has characters that are not allowed."));
}
