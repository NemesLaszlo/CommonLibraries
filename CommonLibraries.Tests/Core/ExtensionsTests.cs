using System.Linq.Expressions;
using CommonLibraries.Core.Helpers;
using CommonLibraries.Tests.Infrastructure;
using DescriptionAttribute = System.ComponentModel.DescriptionAttribute;

namespace CommonLibraries.Tests.Core;

public class ExtensionsTests
{
    private enum Color
    {
        [Description("like the sky")]
        Blue,
        Red
    }

    [Test]
    public void WhereOr_keeps_items_that_match_any_condition()
    {
        Expression<Func<int, bool>>[] conditions = [n => n < 2, other => other > 4];
        Assert.That(Enumerable.Range(1, 5).AsQueryable().WhereOr(conditions), Is.EqualTo([1, 5]));
    }

    // With a plain "or" the second condition would run too, and fail on null.
    [Test]
    public void WhereOr_stops_at_the_first_match()
    {
        Expression<Func<string?, bool>>[] conditions = [s => s == null, s => s!.Length == 1];
        Assert.That(new[] { null, "a", "bb" }.AsQueryable().WhereOr(conditions), Is.EqualTo(new[] { null, "a" }));
    }

    [Test]
    public void WhereOr_without_conditions_is_refused() =>
        Assert.That(() => new[] { 1 }.AsQueryable().WhereOr([]), Throws.ArgumentException);

    [Test]
    public void OrderBy_orders_by_several_property_names()
    {
        var items = new[] { new { A = 1, B = 1 }, new { A = 2, B = 1 }, new { A = 2, B = 2 } }.AsQueryable();
        var ordered = items.OrderBy("A", desc: true, isThenBy: false).OrderBy("B", desc: true, isThenBy: true);
        Assert.That(ordered.Select(i => $"{i.A}{i.B}"), Is.EqualTo(["22", "21", "11"]));
    }

    [Test]
    public void OrderBy_refuses_an_unknown_property() =>
        Assert.That(() => new[] { "a" }.AsQueryable().OrderBy("Size", false, false), Throws.ArgumentException.With.Message.Contains("Size"));

    [Test]
    public void GetOrCreate_stores_what_it_creates()
    {
        var lists = new Dictionary<string, List<int>>();
        lists.GetOrCreate("a").Add(1);
        lists.GetOrCreate("a").Add(2);
        Assert.That(lists["a"], Is.EqualTo([1, 2]));
    }

    [TestCase(typeof(int?), typeof(int), true)]
    [TestCase(typeof(int), typeof(int?), true)]
    [TestCase(typeof(ArgumentNullException), typeof(Exception), true)]
    [TestCase(typeof(Exception), typeof(ArgumentNullException), false)]
    [TestCase(typeof(int), typeof(long), false)]
    public void IgnoreNullableEqualsOrDerivesFrom_compares_types(Type type, Type other, bool expected) =>
        Assert.That(type.IgnoreNullableEqualsOrDerivesFrom(other), Is.EqualTo(expected));

    [Test]
    public void GetBaseType_finds_open_generic_types() => Assert.Multiple(() =>
    {
        Assert.That(typeof(AppException<TestError>).GetBaseType(typeof(AppException), false), Is.EqualTo(typeof(AppException)));
        Assert.That(typeof(Author).GetBaseType(typeof(DbModel<>), true), Is.EqualTo(typeof(DbModel<Author>)));
        Assert.That(typeof(Author).GetBaseType(typeof(List<>), true), Is.Null);
    });

    [Test]
    public void GetAttribute_reads_enum_values() => Assert.Multiple(() =>
    {
        Assert.That(Color.Blue.GetAttribute<DescriptionAttribute>()?.Description, Is.EqualTo("like the sky"));
        Assert.That(Color.Red.GetAttribute<DescriptionAttribute>(), Is.Null);
        Assert.That(((Color)9).GetAttribute<DescriptionAttribute>(), Is.Null);
    });

    [Test]
    public void GetInnerException_searches_the_whole_chain()
    {
        var exception = new InvalidOperationException("outer", new IOException("middle", new TimeoutException("inner")));
        Assert.Multiple(() =>
        {
            Assert.That(exception.GetInnerException<TimeoutException>()?.Message, Is.EqualTo("inner"));
            Assert.That(exception.TryGetInnerException<FormatException>(out var none), Is.False);
            Assert.That(none, Is.Null);
        });
    }

    [Test]
    public void Json_round_trip()
    {
        var json = new Author { Name = "Ada" }.ToJson();
        Assert.Multiple(() =>
        {
            Assert.That(json.FromJson<Author>()?.Name, Is.EqualTo("Ada"));
            Assert.That(((Author)json.FromJson(typeof(Author))!).Name, Is.EqualTo("Ada"));
            Assert.That(new Author { Name = "Ada" }.ToJsonObject()!["Name"]!.GetValue<string>(), Is.EqualTo("Ada"));
            Assert.That(new { a = 1 }.ToJson(indented: true), Does.Contain("\n"));
        });
    }

    [TestCase("512b", 512)]
    [TestCase("15kb", 15 * 1024)]
    [TestCase(" 20 MB ", 20 * 1024 * 1024)]
    [TestCase("3Gb", 3L * 1024 * 1024 * 1024)]
    public void GetSize_reads_sizes(string text, long expected) => Assert.That(SizeHelper.GetSize(text), Is.EqualTo(expected));

    [TestCase("")]
    [TestCase("10")]
    [TestCase("-1kb")]
    [TestCase("1.5mb")]
    [TestCase("99999999999gb")]
    [TestCase("99999999999999999999b")]
    public void GetSize_refuses_everything_else(string text) => Assert.That(() => SizeHelper.GetSize(text), Throws.InstanceOf<FormatException>());
}
