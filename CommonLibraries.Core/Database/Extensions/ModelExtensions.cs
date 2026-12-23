using Microsoft.EntityFrameworkCore.Metadata;

namespace CommonLibraries;

/// <summary>Orders the entities of a model by their foreign keys.</summary>
public static class ModelExtensions
{
    /// <summary>Every entity this one needs through its foreign keys, directly or not. The entity itself is left out.</summary>
    public static IEntityType[] GetModelDependencies(this IEntityType entity)
    {
        var found = new List<IEntityType>();
        var pending = new Queue<IEntityType>([entity]);
        while (pending.TryDequeue(out var current))
            foreach (var principal in principalsOf(current).Where(p => p != entity && !found.Contains(p)))
            {
                found.Add(principal);
                pending.Enqueue(principal);
            }
        return [.. found];
    }

    /// <summary>The entities in an order in which their rows can be inserted: an entity comes after those it refers to.</summary>
    /// <exception cref="InvalidOperationException">Two entities refer to each other, so no such order exists.</exception>
    public static IEntityType[] GetModelsInOrderOfSafeCreation(this IModel model) => inOrder(model.GetEntityTypes(), principalsOf);

    /// <summary>
    /// The same order for whole inheritance trees, each named by its root: a tree comes after everything that any of its
    /// entities, or the entities they own, refers to.
    /// </summary>
    /// <exception cref="InvalidOperationException">Two trees refer to each other, so no such order exists.</exception>
    public static IEntityType[] GetRootsInOrderOfSafeCreation(this IModel model)
    {
        var members = model.GetEntityTypes().ToLookup(rootOf);
        return inOrder(members.Select(m => m.Key), root => members[root]
            .SelectMany(e => e.GetForeignKeys()).Select(fk => rootOf(fk.PrincipalEntityType)).Where(p => p != root).Distinct());
    }

    private static IEntityType[] inOrder(IEnumerable<IEntityType> entities, Func<IEntityType, IEnumerable<IEntityType>> principals)
    {
        var ordered = new List<IEntityType>();
        var path = new List<IEntityType>();
        foreach (var entity in entities)
            visit(entity);
        return [.. ordered];

        void visit(IEntityType entity)
        {
            if (ordered.Contains(entity))
                return;
            var seenAt = path.IndexOf(entity);
            if (seenAt >= 0)
                throw new InvalidOperationException("These entities refer to each other in a circle, so their rows cannot be ordered: "
                    + string.Join(" -> ", path.Skip(seenAt).Append(entity).Select(e => e.DisplayName())));
            path.Add(entity);
            foreach (var principal in principals(entity))
                visit(principal);
            path.RemoveAt(path.Count - 1);
            ordered.Add(entity);
        }
    }

    /// <summary>
    /// The same order in groups: the entities of a group do not refer to each other, so their rows can be inserted at the
    /// same time once the groups before are done.
    /// </summary>
    /// <exception cref="InvalidOperationException">Two entities refer to each other, so no such order exists.</exception>
    public static IEntityType[][] GetModelsInOrderOfParallelSafeCreation(this IModel model)
    {
        var levels = new Dictionary<IEntityType, int>();
        foreach (var entity in model.GetModelsInOrderOfSafeCreation())
            levels[entity] = principalsOf(entity).Select(p => levels[p] + 1).DefaultIfEmpty(0).Max();
        return [.. levels.GroupBy(l => l.Value, l => l.Key).OrderBy(g => g.Key).Select(g => g.ToArray())];
    }

    private static IEntityType rootOf(IEntityType entity) =>
        entity.FindOwnership() is { } ownership ? rootOf(ownership.PrincipalEntityType) : entity.GetRootType();

    private static IEnumerable<IEntityType> principalsOf(IEntityType entity) =>
        entity.GetForeignKeys().Select(fk => fk.PrincipalEntityType).Where(p => p != entity).Distinct();
}
