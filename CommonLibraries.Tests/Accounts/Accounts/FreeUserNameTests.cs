using CommonLibraries.Accounts.Services.Accounts;

namespace CommonLibraries.Tests.Accounts.Accounts;

[Parallelizable(ParallelScope.All)]
public class FreeUserNameTests
{
    [TestCase("Ada", "Ada")]
    [TestCase("a.l_1-2", "a.l_1-2")]
    [TestCase("Ada  Lovelace!", "Ada-Lovelace")]
    [TestCase(@"CORP\ada", "CORP-ada")]
    [TestCase("山田 太郎", "山田-太郎")]
    [TestCase("Ade\u0301", "Ad\u00e9")]
    [TestCase("\ud83d\ude00ada\ud83d", "ada")]
    [TestCase("al", "al")]
    [TestCase("\r\n<>", "user")]
    [TestCase("", "user")]
    [TestCase(null, "user")]
    public void Only_the_characters_of_a_user_name_are_left(string? name, string expected) =>
        Assert.That(FreeUserName.Of(name), Is.EqualTo(expected));

    [Test]
    public void The_other_names_are_not_longer_and_all_different()
    {
        var name = FreeUserName.Of(new string('a', 300));
        Assert.That(name, Has.Length.EqualTo(40));
        var names = FreeUserName.LikeThis(name);
        Assert.Multiple(() =>
        {
            Assert.That(names, Has.All.Length.LessThanOrEqualTo(40));
            Assert.That(names.Select(ComparisonForm.Of).Distinct().Count(), Is.EqualTo(names.Count));
            Assert.That(names[0], Is.EqualTo(name));
            Assert.That(names[1], Does.EndWith("a-2"));
            Assert.That(names[^1], Does.Match("a-[1-9][0-9]{8,9}$"));
        });
    }

    [Test]
    public void A_name_to_show_is_never_cut_in_the_middle_of_a_character()
    {
        Assert.That(ExternalAccountService.DisplayNameOf(new string('a', 255) + "\ud83d\ude00"), Is.EqualTo(new string('a', 255)));
        Assert.That(ExternalAccountService.DisplayNameOf(new string('a', 300)), Has.Length.EqualTo(256));
    }
}
