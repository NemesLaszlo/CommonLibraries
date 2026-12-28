using CommonLibraries.Administration.Models.Audit;

namespace CommonLibraries.Administration.Services.Audit;

/// <summary>Writes down who changed what. An entry is saved together with the change it is about, or not at all.</summary>
public interface IAuditService
{
    /// <summary>
    /// Adds an entry to the context of the application. The <c>SaveChangesAsync</c> that saves the change saves the entry too. A change
    /// made with <c>ExecuteUpdateAsync</c> or another direct statement needs a transaction around the statement and that save. When a
    /// save fails and the code goes on with the same context, it clears the context and adds the entry again.
    /// </summary>
    /// <param name="kind">What happened: a value of an enum that was registered with <see cref="AdministrationBuilder.AddAuditKinds{TKind}"/>.</param>
    /// <param name="accountId">The account it is about.</param>
    /// <param name="target">
    /// What else it is about, as a kind and an id, such as <c>Order 10042</c>. Never a text that somebody wrote: that is a change.
    /// </param>
    /// <param name="changes">The fields that changed.</param>
    /// <param name="actor">Who did it. Without it, the signed-in user of the request, or nobody outside a request.</param>
    /// <exception cref="ArgumentException">The kind was not registered, or a value is of a type that the audit does not know.</exception>
    void Add(Enum kind, Guid? accountId = null, string? target = null, IEnumerable<AuditChange>? changes = null, AuditActor? actor = null);

    /// <summary>
    /// The named properties of an entity whose value differs from that in the database. Call it before the save. A new entity has no old
    /// values, one that is being deleted no new ones.
    /// </summary>
    /// <param name="entity">An entity that the context of the application tracks.</param>
    /// <param name="fields">The names of the properties that may be in the audit.</param>
    /// <param name="withoutValues">More names. The audit says that these changed, but not from what to what.</param>
    /// <exception cref="ArgumentException">The context does not track the entity.</exception>
    /// <exception cref="InvalidOperationException">The entity has no such property.</exception>
    IReadOnlyList<AuditChange> ChangesOf<TEntity>(TEntity entity, IEnumerable<string> fields, IEnumerable<string>? withoutValues = null)
        where TEntity : class;
}
