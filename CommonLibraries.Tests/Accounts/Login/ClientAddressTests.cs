using System.Net;
using CommonLibraries.Accounts.Services.Login;

namespace CommonLibraries.Tests.Accounts.Login;

public class ClientAddressTests
{
    [TestCase("203.0.113.7", "203.0.113.7", true)]
    [TestCase("203.0.113.7", "::ffff:203.0.113.7", true)]
    [TestCase("203.0.113.7", "203.0.113.8", false)]
    [TestCase("::ffff:203.0.113.7", "::ffff:203.0.113.8", false)]
    [TestCase("2001:db8:1::1", "2001:db8:1:ffff::2", true)]
    [TestCase("2001:db8:1::1", "2001:db8:2::1", false)]
    [TestCase("203.0.113.7", null, false)]
    [TestCase(null, null, true)]
    public void One_client_is_an_address_or_a_network_of_IPv6(string? first, string? second, bool same) =>
        Assert.That(hashOf(first) == hashOf(second), Is.EqualTo(same));

    [Test]
    public void The_address_itself_is_not_stored() => Assert.That(hashOf("203.0.113.7"), Does.Match("^[0-9a-f]{64}$"));

    private static string? hashOf(string? address) => ClientAddress.HashOf(address == null ? null : IPAddress.Parse(address));
}
