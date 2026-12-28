using CommonLibraries.Administration.Models.Audit;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>The kinds of audit entries, from the enum of the library and those of the application.</summary>
internal sealed class AuditKinds
{
    private readonly HashSet<Type> _enums = [];

    // Some databases do not tell upper and lower case apart.
    private readonly Dictionary<string, Type> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of all kinds.</summary>
    public IEnumerable<string> All => _names.Keys;

    /// <summary>True when the kind is one of a registered enum.</summary>
    public bool Contains(Enum kind) => _enums.Contains(kind.GetType()) && Enum.IsDefined(kind.GetType(), kind);

    /// <exception cref="ArgumentException">A name is taken or too long.</exception>
    public void Add<TKind>() where TKind : struct, Enum
    {
        foreach (var name in Enum.GetNames<TKind>())
        {
            if (name.Length > AuditEntry.KindLength)
                throw new ArgumentException($"The name of the audit kind {typeof(TKind).Name}.{name} is longer than {AuditEntry.KindLength} characters.");
            if (_names.TryAdd(name, typeof(TKind)))
                continue;
            var taken = _names.First(other => other.Key.Equals(name, StringComparison.OrdinalIgnoreCase));
            throw new ArgumentException($"The audit kinds {taken.Value.Name}.{taken.Key} and {typeof(TKind).Name}.{name} have the same name, so " +
                "nobody could tell their entries apart. Give one of them another name.");
        }
        _enums.Add(typeof(TKind));
    }
}
