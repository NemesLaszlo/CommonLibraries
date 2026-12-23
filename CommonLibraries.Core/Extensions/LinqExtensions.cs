using System.Linq.Expressions;
using System.Reflection;

namespace CommonLibraries;

/// <summary>Extension methods for dictionaries and for queries that are put together at run time.</summary>
public static class LinqExtensions
{
    /// <summary>The value of the key; a new one is created and stored when there is none.</summary>
    public static TValue GetOrCreate<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key)
        where TValue : new() where TKey : notnull
    {
        if (!dictionary.TryGetValue(key, out var value))
            dictionary[key] = value = new TValue();
        return value;
    }

    /// <summary>Keeps the items that match at least one of the conditions.</summary>
    /// <exception cref="ArgumentException">There are no conditions.</exception>
    public static IQueryable<T> WhereOr<T>(this IQueryable<T> items, IReadOnlyCollection<Expression<Func<T, bool>>> orStatements) =>
        items.Where(JoinExpressions(Expression.OrElse, orStatements));

    /// <summary>Orders by a property that is known only by its name.</summary>
    /// <param name="source">The query to order.</param>
    /// <param name="orderByProperty">The name of a public property.</param>
    /// <param name="desc">True for a descending order.</param>
    /// <param name="isThenBy">True to add to an existing order, false to start a new one.</param>
    /// <exception cref="ArgumentException">There is no such property.</exception>
    public static IQueryable<TEntity> OrderBy<TEntity>(this IQueryable<TEntity> source, string orderByProperty, bool desc, bool isThenBy)
    {
        var method = (isThenBy, desc) switch
        {
            (false, false) => nameof(Queryable.OrderBy),
            (false, true) => nameof(Queryable.OrderByDescending),
            (true, false) => nameof(Queryable.ThenBy),
            (true, true) => nameof(Queryable.ThenByDescending)
        };
        var type = typeof(TEntity);
        var property = type.GetProperty(orderByProperty, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new ArgumentException($"{type.Name} has no property '{orderByProperty}' to order by.", nameof(orderByProperty));
        var parameter = Expression.Parameter(type, "e");
        var selector = Expression.Lambda(Expression.Property(parameter, property), parameter);
        return source.Provider.CreateQuery<TEntity>(Expression.Call(
            typeof(Queryable), method, [type, property.PropertyType], source.Expression, Expression.Quote(selector)));
    }

    /// <summary>The same expression with one parameter in place of another.</summary>
    public static T ReplaceParameter<T>(T expression, ParameterExpression toReplace, ParameterExpression replacement) where T : Expression =>
        (T)new ExpressionReplacer(e => e == toReplace ? replacement : e).Visit(expression)!;

    /// <summary>Joins lambdas into one, for example with <c>Expression.AndAlso</c>.</summary>
    /// <exception cref="ArgumentException">There are no expressions.</exception>
    public static Expression<Func<T, TReturn>> JoinExpressions<T, TReturn>(Func<Expression, Expression, BinaryExpression> joiner,
        IReadOnlyCollection<Expression<Func<T, TReturn>>> expressions)
    {
        if (expressions.Count == 0)
            throw new ArgumentException("No expressions were provided.", nameof(expressions));
        var parameter = expressions.First().Parameters.Single();
        var body = expressions.Select(e => ReplaceParameter(e.Body, e.Parameters.Single(), parameter)).Aggregate(joiner);
        return Expression.Lambda<Func<T, TReturn>>(body, parameter);
    }
}

/// <summary>Replaces nodes of an expression tree.</summary>
/// <param name="replacer">Returns the node to use in place of the one it gets.</param>
public class ExpressionReplacer(Func<Expression, Expression> replacer) : ExpressionVisitor
{
    /// <inheritdoc />
    public override Expression? Visit(Expression? node) => node == null ? null : base.Visit(replacer(node));
}
