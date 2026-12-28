using CommonLibraries.Administration.Settings;

namespace CommonLibraries.Tests.Administration.Settings;

public class WebLinkTests
{
    [TestCase(null, true)]
    [TestCase("", true)]
    [TestCase("https://www.example.com/privacy?lang=en#top", true)]
    [TestCase("HTTP://example.com", true)]
    [TestCase("mailto:help@example.com", false)]
    [TestCase("/privacy", false)]
    [TestCase("//example.com", false)]
    [TestCase("www.example.com", false)]
    [TestCase("https:example.com", false)]
    [TestCase("https://", false)]
    [TestCase("javascript:alert(1)", false)]
    [TestCase("java\nscript:alert(1)", false)]
    [TestCase(" https://example.com", false)]
    [TestCase("data:text/html,x", false)]
    [TestCase("file:///etc/passwd", false)]
    [TestCase(5, false)]
    public void Only_addresses_of_pages_are_links(object? value, bool isLink) => Assert.That(new WebLinkAttribute().IsValid(value), Is.EqualTo(isLink));

    [TestCase("mailto:help@example.com", true)]
    [TestCase("mailto:help@example.com?subject=Order", true)]
    [TestCase("https://example.com", true)]
    [TestCase("mailto:", false)]
    [TestCase("mailto:help", false)]
    [TestCase("javascript:alert(1)", false)]
    public void Mail_is_allowed_where_the_setting_says_so(string value, bool isLink) =>
        Assert.That(new WebLinkAttribute { AllowMail = true }.IsValid(value), Is.EqualTo(isLink));
}
