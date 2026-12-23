namespace CommonLibraries.Tests.Core;

public class DomainClassTests
{
    private sealed class Model : IDomainClass
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        public int Number { get; set; }

        public string Secret { private get; set; } = "";

        public string this[int index] => index.ToString();

        public string ReadSecret() => Secret;
    }

    private sealed class Dto : IDomainClass
    {
        public int Id { get; set; }

        public string? Name { get; set; }

        public string Number { get; set; } = "unchanged";

        public string Secret { get; private set; } = "unchanged";

        public string this[int index] => index.ToString();
    }

    private sealed class Plain
    {
        public string? Name { get; set; }
    }

    [Test]
    public void Convert_copies_properties_with_the_same_name_and_type()
    {
        var dto = new Model { Id = 1, Name = "Ada", Number = 5, Secret = "s" }.Convert<Dto>();
        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(1));
            Assert.That(dto.Name, Is.EqualTo("Ada"));
            Assert.That(dto.Number, Is.EqualTo("unchanged"), "another type");
            Assert.That(dto.Secret, Is.EqualTo("unchanged"), "not public on both sides");
        });
    }

    [Test]
    public void Ignored_properties_keep_their_value()
    {
        var target = new Dto { Id = 9, Name = "Old" };
        target.CopyPropertiesFrom(new Model { Id = 1, Name = "New" }, nameof(Dto.Id));
        Assert.That((target.Id, target.Name), Is.EqualTo((9, "New")));
        new Model { Id = 2, Name = "Newer" }.CopyPropertiesTo(target, nameof(Dto.Name));
        Assert.That((target.Id, target.Name), Is.EqualTo((2, "New")));
    }

    [Test]
    public void Unsafe_methods_accept_any_class()
    {
        var plain = new Model { Name = "Ada" }.UnsafeConvert<Plain>();
        Assert.That(plain.Name, Is.EqualTo("Ada"));
        plain.Name = "Grace";
        var model = new Model();
        model.UnsafeCopyFrom(plain);
        Assert.That(model.Name, Is.EqualTo("Grace"));
        model.Name = "Edsger";
        model.UnsafeCopyTo(plain);
        Assert.That(plain.Name, Is.EqualTo("Edsger"));
    }

    [Test]
    public void Converting_null_gives_an_empty_object() => Assert.That(((Model?)null).Convert<Dto>().Id, Is.Zero);

    [Test]
    public void Test_model_can_hold_its_secret() => Assert.That(new Model { Secret = "s" }.ReadSecret(), Is.EqualTo("s"));
}
