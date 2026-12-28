using CommonLibraries.Accounts.Services.Sessions;

namespace CommonLibraries.Tests.Accounts.Sessions;

public class DeviceNameTests
{
    private const string Windows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ";
    private const string Mac = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) ";
    private const string Linux = "Mozilla/5.0 (X11; Linux x86_64) ";
    private const string Android = "Mozilla/5.0 (Linux; Android 10; K) ";
    private const string IPhone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) ";
    private const string IPad = "Mozilla/5.0 (iPad; CPU OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) ";
    private const string Chrome = "AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 ";

    [TestCase(Windows + Chrome + "Safari/537.36", "Chrome on Windows")]
    [TestCase(Mac + Chrome + "Safari/537.36", "Chrome on macOS")]
    [TestCase(Linux + Chrome + "Safari/537.36", "Chrome on Linux")]
    [TestCase(Android + Chrome + "Mobile Safari/537.36", "Chrome on Android")]
    [TestCase(IPhone + "CriOS/143.0.7499.38 Mobile/15E148 Safari/604.1", "Chrome on iPhone")]
    [TestCase(Windows + Chrome + "Safari/537.36 Edg/143.0.0.0", "Edge on Windows")]
    [TestCase(Android + Chrome + "Mobile Safari/537.36 EdgA/143.0.0.0", "Edge on Android")]
    [TestCase(IPhone + "Version/18.0 EdgiOS/143.0.3650.0 Mobile/15E148 Safari/604.1", "Edge on iPhone")]
    [TestCase("Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:146.0) Gecko/20100101 Firefox/146.0", "Firefox on Windows")]
    [TestCase("Mozilla/5.0 (Macintosh; Intel Mac OS X 10.15; rv:146.0) Gecko/20100101 Firefox/146.0", "Firefox on macOS")]
    [TestCase("Mozilla/5.0 (X11; Ubuntu; Linux x86_64; rv:146.0) Gecko/20100101 Firefox/146.0", "Firefox on Linux")]
    [TestCase("Mozilla/5.0 (Android 15; Mobile; rv:146.0) Gecko/146.0 Firefox/146.0", "Firefox on Android")]
    [TestCase(IPad + "FxiOS/146.0 Mobile/15E148 Safari/605.1.15", "Firefox on iPad")]
    [TestCase(Mac + "AppleWebKit/605.1.15 (KHTML, like Gecko) Version/26.1 Safari/605.1.15", "Safari on macOS")]
    [TestCase(IPhone + "Version/18.5 Mobile/15E148 Safari/604.1", "Safari on iPhone")]
    [TestCase(IPad + "Version/18.5 Mobile/15E148 Safari/604.1", "Safari on iPad")]
    [TestCase(Windows + Chrome + "Safari/537.36 OPR/125.0.0.0", "Opera on Windows")]
    [TestCase(Android + Chrome + "Mobile Safari/537.36 OPR/93.0.0.0", "Opera on Android")]
    [TestCase("Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) SamsungBrowser/29.0 Chrome/136.0.0.0 Mobile Safari/537.36", "Samsung Internet on Android")]
    [TestCase("ShopApp/1.0 (Android 15)", "Android")]
    [TestCase("curl/8.17.0", null)]
    [TestCase("", null)]
    [TestCase(null, null)]
    public void The_browser_and_the_system_are_named(string? userAgent, string? expected) => Assert.That(DeviceName.Of(userAgent), Is.EqualTo(expected));

    [Test]
    public void Every_name_is_short_and_a_long_header_is_not_read_to_the_end()
    {
        Assert.That(DeviceName.Of(new string('x', 1_000_000) + Windows + Chrome), Is.Null);
        Assert.That(DeviceName.Of(Windows + Chrome + new string('x', 1_000_000)), Is.EqualTo("Chrome on Windows"));
        Assert.That("Samsung Internet on Windows".Length, Is.LessThan(DeviceName.MaxLength), "the longest one");
    }
}
