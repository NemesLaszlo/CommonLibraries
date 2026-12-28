using CommonLibraries.Accounts.Services.Login.Directory;

namespace CommonLibraries.Tests.Accounts.Login.Directory;

public class DomainNameTests
{
    [TestCase("CN=Ada,OU=Staff,DC=corp,DC=example,DC=com", "corp.example.com")]
    [TestCase("DC=example, dc=com ", "example.com")]
    [TestCase("CN=Ada", "")]
    [TestCase("", "")]
    // Names that somebody could give to an entry, to make it look like one of another domain.
    [TestCase(@"CN=Eve,OU=a\,DC=corp,DC=example,DC=com", "example.com")]
    [TestCase(@"CN=Eve\,DC=corp,DC=example,DC=com", "example.com")]
    [TestCase(@"CN=Eve\\,DC=corp,DC=example,DC=com", "corp.example.com")]
    [TestCase(@"CN=Eve\\\,DC=corp,DC=example,DC=com", "example.com")]
    [TestCase("DC=corp,OU=a,DC=example,DC=com", "example.com")]
    public void The_domain_comes_from_the_end_of_the_name(string distinguishedName, string expected) =>
        Assert.That(DomainName.Of(distinguishedName), Is.EqualTo(expected));

    [TestCase("example.com", "Example.com", true)]
    [TestCase("corp.example.com", "example.com", true)]
    [TestCase("example.com", "corp.example.com", false)]
    [TestCase("badexample.com", "example.com", false)]
    [TestCase("example.com", "", false)]
    public void A_domain_is_in_those_above_it(string domain, string other, bool expected) => Assert.That(DomainName.IsIn(domain, other), Is.EqualTo(expected));

    [Test]
    public void The_top_entry_has_all_parts() => Assert.That(DomainName.RootOf("corp.example.com"), Is.EqualTo("DC=corp,DC=example,DC=com"));
}
