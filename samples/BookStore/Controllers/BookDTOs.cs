using System.ComponentModel.DataAnnotations;
using CommonLibraries;
using CommonLibraries.Core.Pagination;

namespace BookStore.Controllers;

public class CreateBookDTO : IDomainClass
{
    [Required, StringLength(13, MinimumLength = 10)]
    public string Isbn { get; set; } = "";

    [Required, StringLength(200)]
    public string Title { get; set; } = "";

    [Required, StringLength(100)]
    public string Author { get; set; } = "";

    [Range(1450, 2100)]
    public int Year { get; set; }
}

public class BookDTO : CreateBookDTO
{
    public int Id { get; set; }
}

/// <summary>The properties a caller may order by.</summary>
public enum BookOrder
{
    Title,
    Author,
    Year
}

public class BookQueryDTO : SimpleQueryInputDTO<BookOrder>
{
    /// <summary>Words to find in the title or the author.</summary>
    public string[]? Search { get; set; }
}
