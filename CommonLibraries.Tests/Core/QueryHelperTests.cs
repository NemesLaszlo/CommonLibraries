using System.ComponentModel.DataAnnotations;
using CommonLibraries.Core.Pagination;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Core;

public class QueryHelperTests
{
    private enum BookOrder
    {
        Isbn,
        Pages,
        Writer
    }

    private SqliteLibrary _library = null!;
    private LibraryDbContext _db = null!;

    [SetUp]
    public async Task CreateBooks()
    {
        _library = new SqliteLibrary();
        _db = _library.CreateContext();
        var (ada, bob) = (new Author { Name = "Ada" }, new Author { Name = "Bob" });
        _db.AddRange(
            new Book { Isbn = "1", Pages = 300, Author = bob },
            new Book { Isbn = "2", Pages = 100, Author = ada },
            new Book { Isbn = "3", Pages = 100, Author = bob });
        await _db.SaveChangesAsync();
    }

    [TearDown]
    public void DropBooks()
    {
        _db.Dispose();
        _library.Dispose();
    }

    [Test]
    public async Task A_page_knows_the_number_of_all_items()
    {
        var page = await _db.Books.PerformQuery(new SimpleQueryInputDTO<BookOrder> { OrderBy = BookOrder.Isbn, OrderByAsc = false, Offset = 1, Count = 1 },
            books => books.Select(b => b.Isbn), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(page.Items, Is.EqualTo(["2"]));
            Assert.That((page.TotalItemCount, page.Offset, page.Count), Is.EqualTo((3, 1, (int?)1)));
        });
    }

    [Test]
    public async Task Without_a_page_size_everything_after_the_offset_is_returned()
    {
        var page = await _db.Books.PerformQuery(new SimpleQueryInputDTO<BookOrder> { Offset = 1 }, books => books.Select(b => b.Isbn), CancellationToken.None);
        Assert.That(page.Items, Is.EqualTo(["2", "3"]));
        Assert.That(page.Count, Is.Null);
    }

    [Test]
    public async Task Several_properties_order_one_after_the_other()
    {
        var input = new QueryInput<BookOrder>
        {
            OrderBy = [new OrderByDTO<BookOrder> { By = BookOrder.Pages }, new OrderByDTO<BookOrder> { By = BookOrder.Isbn, Desc = true }]
        };
        var page = await _db.Books.PerformQuery(input, books => books.Select(b => b.Isbn), CancellationToken.None);
        Assert.That(page.Items, Is.EqualTo(["3", "2", "1"]));
    }

    [Test]
    public async Task Equal_items_are_ordered_by_the_tie_breaker()
    {
        // The books with 100 pages were added the other way round.
        var input = new SimpleQueryInputDTO<BookOrder> { OrderBy = BookOrder.Pages };
        _db.Books.Add(new Book { Isbn = "0", Pages = 100, AuthorId = _db.Authors.First().Id });
        await _db.SaveChangesAsync();
        var page = await _db.Books.PerformQuery(input, books => books.Select(b => b.Isbn), CancellationToken.None, tieBreaker: nameof(Book.Isbn));
        Assert.That(page.Items, Is.EqualTo(["0", "2", "3", "1"]));
        input.OrderBy = BookOrder.Isbn;
        Assert.That(_db.Books.ApplyOrderBy(input, tieBreaker: nameof(Book.Isbn)).ToQueryString().Split("Isbn\"").Length, Is.EqualTo(3), "ordered once");
    }

    [TestCase(-1, null)]
    [TestCase(null, -1)]
    public void A_page_cannot_be_negative(int? offset, int? count)
    {
        var input = new SimpleQueryInputDTO<BookOrder> { Offset = offset, Count = count };
        Assert.That(() => _db.Books.PerformQuery(input, books => books, CancellationToken.None), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(Validator.TryValidateObject(input, new ValidationContext(input), null, validateAllProperties: true), Is.False);
    }

    [Test]
    public async Task Names_can_be_mapped_to_other_properties()
    {
        var input = new SimpleQueryInputDTO<BookOrder> { OrderBy = BookOrder.Writer };
        var page = await _db.Books.PerformQuery(input, books => books.Select(b => b.AuthorId), CancellationToken.None,
            new Dictionary<string, string> { ["Writer"] = nameof(Book.AuthorId) });
        Assert.That(page.Items, Is.Ordered);
    }

    [Test]
    public async Task Lists_in_memory_work_without_a_database()
    {
        var page = await new[] { 1, 2, 3 }.AsQueryable().PerformQueryNonAsync(new PaginationInputDTO { Offset = 1, Count = 5 });
        Assert.That(page.Items, Is.EqualTo([2, 3]));
    }

    [Test]
    public void An_order_that_is_not_in_the_list_is_refused() =>
        Assert.That(() => new SimpleOrderByInputDTO<BookOrder> { OrderBy = (BookOrder)99 }.OrderByDetails(), Throws.ArgumentException);

    [Test]
    public void A_simple_input_becomes_a_full_one()
    {
        var input = new SimpleQueryInputDTO<BookOrder> { OrderBy = BookOrder.Pages, OrderByAsc = false, Count = 5, Offset = 10 }
            .CreateNonSimpleQueryInput<QueryInput<BookOrder>>();
        Assert.Multiple(() =>
        {
            Assert.That(input.OrderByDetails(), Is.EqualTo([("Pages", true)]));
            Assert.That((input.Count, input.Offset), Is.EqualTo(((int?)5, (int?)10)));
        });
    }
}
