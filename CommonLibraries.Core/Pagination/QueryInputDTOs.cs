using System.ComponentModel.DataAnnotations;

namespace CommonLibraries.Core.Pagination;

/// <summary>Which page of a list to return.</summary>
public interface IPaginationInput
{
    /// <summary>The page size; null returns everything after <see cref="Offset"/>.</summary>
    int? Count { get; set; }

    /// <summary>How many items to skip.</summary>
    int? Offset { get; set; }
}

/// <summary>How to order a list.</summary>
public interface IOrderByInput
{
    /// <summary>The properties to order by, the most important first.</summary>
    (string propertyName, bool desc)[] OrderByDetails();
}

/// <summary>Page and order together.</summary>
public interface IQueryInput : IOrderByInput, IPaginationInput
{
}

/// <inheritdoc cref="IPaginationInput" />
public class PaginationInputDTO : IPaginationInput
{
    /// <inheritdoc />
    [Range(0, int.MaxValue)]
    public int? Count { get; set; }

    /// <inheritdoc />
    [Range(0, int.MaxValue)]
    public int? Offset { get; set; }
}

/// <summary>Orders by one property. The names of the enum are the properties a caller may order by.</summary>
public class SimpleOrderByInputDTO<TEnum> : IOrderByInput where TEnum : struct, Enum
{
    private TEnum? _orderBy;
    private bool? _orderByAsc;

    /// <summary>The property to order by.</summary>
    public TEnum OrderBy
    {
        get => _orderBy ?? DefaultOrderBy;
        set => _orderBy = value;
    }

    /// <summary>True for an ascending order.</summary>
    public bool OrderByAsc
    {
        get => _orderByAsc ?? DefaultOrderByAsc;
        set => _orderByAsc = value;
    }

    /// <summary>The property used when the caller names none: the first of the enum.</summary>
    protected virtual TEnum DefaultOrderBy => Enum.GetValues<TEnum>().FirstOrDefault();

    /// <summary>The direction used when the caller gives none: ascending.</summary>
    protected virtual bool DefaultOrderByAsc => true;

    /// <inheritdoc />
    public (string propertyName, bool desc)[] OrderByDetails() => [(OrderByDTO<TEnum>.NameOf(OrderBy), !OrderByAsc)];
}

/// <summary>Orders by several properties. The names of the enum are the properties a caller may order by.</summary>
public class OrderByInputDTO<TEnum> : IOrderByInput where TEnum : struct, Enum
{
    /// <summary>The properties to order by, the most important first.</summary>
    public required OrderByDTO<TEnum>[] OrderBy { get; set; }

    /// <inheritdoc />
    public (string propertyName, bool desc)[] OrderByDetails() =>
        [.. (OrderBy ?? []).Select(e => (OrderByDTO<TEnum>.NameOf(e.By), e.Desc))];
}

/// <summary>A page, ordered by one property. Fits a query string.</summary>
public class SimpleQueryInputDTO<TEnum> : SimpleOrderByInputDTO<TEnum>, IQueryInput, IDomainClass where TEnum : struct, Enum
{
    /// <inheritdoc />
    [Range(0, int.MaxValue)]
    public int? Count { get; set; }

    /// <inheritdoc />
    [Range(0, int.MaxValue)]
    public int? Offset { get; set; }

    /// <summary>The same query in the form that can hold several properties to order by.</summary>
    public T CreateNonSimpleQueryInput<T>() where T : QueryInput<TEnum>
    {
        var input = Activator.CreateInstance<T>();
        input.CopyPropertiesFrom(this);
        input.OrderBy = [new OrderByDTO<TEnum> { By = OrderBy, Desc = !OrderByAsc }];
        return input;
    }
}

/// <summary>A page, ordered by several properties. Fits a request body.</summary>
public class QueryInput<TEnum> : OrderByInputDTO<TEnum>, IQueryInput, IDomainClass where TEnum : struct, Enum
{
    /// <inheritdoc />
    [Range(0, int.MaxValue)]
    public int? Count { get; set; }

    /// <inheritdoc />
    [Range(0, int.MaxValue)]
    public int? Offset { get; set; }
}

/// <summary>One property to order by.</summary>
public class OrderByDTO<TEnum> where TEnum : struct, Enum
{
    /// <summary>The property.</summary>
    public required TEnum By { get; set; }

    /// <summary>True for a descending order.</summary>
    public bool Desc { get; set; }

    internal static string NameOf(TEnum value) => Enum.GetName(value)
        ?? throw new ArgumentException($"{value} is not a value of {typeof(TEnum).Name} to order by.");
}
