using CommonLibraries.Core.Pagination;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries;

/// <summary>
/// Runs a query for one page: counts all items, applies the order and the page, and converts the models that were read.
/// The <c>NonAsync</c> forms are for lists in memory, which cannot be read asynchronously.
/// </summary>
public static class QueryHelper
{
    /// <summary>Reads one page in the given order.</summary>
    /// <param name="query">The filtered query.</param>
    /// <param name="input">The page and the order.</param>
    /// <param name="selector">Converts the models of the page.</param>
    /// <param name="cancelToken">Cancels the database calls.</param>
    /// <param name="orderByNameMapping">Maps names in the input to properties of <typeparamref name="TModel"/> that are called differently.</param>
    /// <param name="tieBreaker">
    /// A property with unique values, such as the key. It orders items that are equal in the given order; without it such
    /// items can be on two pages, or on none.
    /// </param>
    public static Task<PaginationDTO<TDTO>> PerformQuery<TModel, TDTO>(this IQueryable<TModel> query, IQueryInput input,
        Func<TModel[], Task<IEnumerable<TDTO>>> selector, CancellationToken cancelToken, Dictionary<string, string>? orderByNameMapping = null,
        string? tieBreaker = null) =>
        read(query, input, input, selector, orderByNameMapping, tieBreaker, true, cancelToken);

    /// <inheritdoc cref="PerformQuery{TModel,TDTO}(IQueryable{TModel},IQueryInput,Func{TModel[],Task{IEnumerable{TDTO}}},CancellationToken,Dictionary{string,string},string)" />
    public static Task<PaginationDTO<TDTO>> PerformQuery<TModel, TDTO>(this IQueryable<TModel> query, IQueryInput input,
        Func<TModel[], IEnumerable<TDTO>> selector, CancellationToken cancelToken, Dictionary<string, string>? orderByNameMapping = null,
        string? tieBreaker = null) =>
        read(query, input, input, wrap(selector), orderByNameMapping, tieBreaker, true, cancelToken);

    /// <summary>Reads one page. The query should have an order already, or the pages may overlap.</summary>
    public static Task<PaginationDTO<T>> PerformQuery<T>(this IQueryable<T> query, IPaginationInput input, CancellationToken cancelToken) =>
        read(query, input, null, wrap<T, T>(e => e), null, null, true, cancelToken);

    /// <inheritdoc cref="PerformQuery{T}(IQueryable{T},IPaginationInput,CancellationToken)" />
    public static Task<PaginationDTO<TDTO>> PerformQuery<TModel, TDTO>(this IQueryable<TModel> query, IPaginationInput input,
        Func<TModel[], Task<IEnumerable<TDTO>>> selector, CancellationToken cancelToken) =>
        read(query, input, null, selector, null, null, true, cancelToken);

    /// <inheritdoc cref="PerformQuery{T}(IQueryable{T},IPaginationInput,CancellationToken)" />
    public static Task<PaginationDTO<TDTO>> PerformQuery<TModel, TDTO>(this IQueryable<TModel> query, IPaginationInput input,
        Func<TModel[], IEnumerable<TDTO>> selector, CancellationToken cancelToken) =>
        read(query, input, null, wrap(selector), null, null, true, cancelToken);

    /// <summary>Takes one page of a list in memory, in the given order.</summary>
    public static Task<PaginationDTO<TDTO>> PerformQueryNonAsync<TModel, TDTO>(this IQueryable<TModel> query, IQueryInput input,
        Func<TModel[], Task<IEnumerable<TDTO>>> selector, Dictionary<string, string>? orderByNameMapping = null,
        string? tieBreaker = null) =>
        read(query, input, input, selector, orderByNameMapping, tieBreaker, false, default);

    /// <inheritdoc cref="PerformQueryNonAsync{TModel,TDTO}(IQueryable{TModel},IQueryInput,Func{TModel[],Task{IEnumerable{TDTO}}},Dictionary{string,string},string)" />
    public static Task<PaginationDTO<TDTO>> PerformQueryNonAsync<TModel, TDTO>(this IQueryable<TModel> query, IQueryInput input,
        Func<TModel[], IEnumerable<TDTO>> selector, Dictionary<string, string>? orderByNameMapping = null,
        string? tieBreaker = null) =>
        read(query, input, input, wrap(selector), orderByNameMapping, tieBreaker, false, default);

    /// <summary>Takes one page of a list in memory.</summary>
    public static Task<PaginationDTO<T>> PerformQueryNonAsync<T>(this IQueryable<T> query, IPaginationInput input) =>
        read(query, input, null, wrap<T, T>(e => e), null, null, false, default);

    /// <inheritdoc cref="PerformQueryNonAsync{T}(IQueryable{T},IPaginationInput)" />
    public static Task<PaginationDTO<TDTO>> PerformQueryNonAsync<TModel, TDTO>(this IQueryable<TModel> query, IPaginationInput input,
        Func<TModel[], Task<IEnumerable<TDTO>>> selector) =>
        read(query, input, null, selector, null, null, false, default);

    /// <inheritdoc cref="PerformQueryNonAsync{T}(IQueryable{T},IPaginationInput)" />
    public static Task<PaginationDTO<TDTO>> PerformQueryNonAsync<TModel, TDTO>(this IQueryable<TModel> query, IPaginationInput input,
        Func<TModel[], IEnumerable<TDTO>> selector) =>
        read(query, input, null, wrap(selector), null, null, false, default);

    /// <summary>Applies the order of the input to a query.</summary>
    /// <param name="query">The query to order.</param>
    /// <param name="input">The order.</param>
    /// <param name="nameMappings">Maps names in the input to properties of <typeparamref name="T"/> that are called differently.</param>
    /// <param name="tieBreaker">A property with unique values, which orders the items that are equal otherwise.</param>
    public static IQueryable<T> ApplyOrderBy<T>(this IQueryable<T> query, IOrderByInput input, Dictionary<string, string>? nameMappings = null,
        string? tieBreaker = null)
    {
        var order = input.OrderByDetails().Select(o => (Name: nameMappings?.GetValueOrDefault(o.propertyName) ?? o.propertyName, o.desc)).ToList();
        if (tieBreaker != null)
            order.Add((tieBreaker, false));
        // SQL Server does not take a column twice, and the second time changes nothing.
        foreach (var (index, (name, desc)) in order.DistinctBy(o => o.Name).Index())
            query = query.OrderBy(name, desc, isThenBy: index > 0);
        return query;
    }

    private static Func<TModel[], Task<IEnumerable<TDTO>>> wrap<TModel, TDTO>(Func<TModel[], IEnumerable<TDTO>> selector) =>
        models => Task.FromResult(selector(models));

    private static async Task<PaginationDTO<TDTO>> read<TModel, TDTO>(IQueryable<TModel> query, IPaginationInput page, IOrderByInput? order,
        Func<TModel[], Task<IEnumerable<TDTO>>> selector, Dictionary<string, string>? orderByNameMapping, string? tieBreaker, bool async,
        CancellationToken cancelToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(page.Offset ?? 0, nameof(page.Offset));
        ArgumentOutOfRangeException.ThrowIfNegative(page.Count ?? 0, nameof(page.Count));
        var total = async ? await query.CountAsync(cancelToken) : query.Count();
        if (order != null)
            query = query.ApplyOrderBy(order, orderByNameMapping, tieBreaker);
        if (page.Offset is { } offset)
            query = query.Skip(offset);
        if (page.Count is { } count)
            query = query.Take(count);
        var models = async ? await query.ToArrayAsync(cancelToken) : [.. query];
        return new PaginationDTO<TDTO>
        {
            TotalItemCount = total,
            Offset = page.Offset ?? 0,
            Count = page.Count,
            Items = await selector(models)
        };
    }
}
