using CommonLibraries.Accounts.Services.Sessions;
using CommonLibraries.Administration.Models.Audit;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CommonLibraries.Administration.Services.Audit;

internal sealed class AuditService(IAdministrationDbContext db, AuditKinds kinds, ServerName server, IHttpContextAccessor http, TimeProvider clock)
    : IAuditService
{
    public void Add(Enum kind, Guid? accountId = null, string? target = null, IEnumerable<AuditChange>? changes = null, AuditActor? actor = null)
    {
        if (!kinds.Contains(kind))
            throw new ArgumentException($"The audit does not know the kind {kind.GetType().Name}.{kind}. Register its enum in " +
                $"AddAdministration: admin => admin.AddAuditKinds<{kind.GetType().Name}>().", nameof(kind));
        var request = http.HttpContext;
        db.AuditEntries.Add(new AuditEntry
        {
            At = clock.GetUtcNow().UtcDateTime,
            Kind = kind.ToString(),
            ActorId = actor == null ? SignedInUser.AccountOf(request?.User) : actor.AccountId,
            ActorName = actor?.Name?.ToColumn(AuditEntry.ActorNameLength),
            AccountId = accountId,
            Target = target?.ToColumn(AuditEntry.TargetLength),
            Server = server.Value,
            RequestId = request?.TraceIdentifier.ToColumn(AuditEntry.RequestIdLength),
            Changes = AuditChanges.ToJson(changes)
        });
    }

    public IReadOnlyList<AuditChange> ChangesOf<TEntity>(TEntity entity, IEnumerable<string> fields, IEnumerable<string>? withoutValues = null)
        where TEntity : class
    {
        var entry = db.Database.GetService<ICurrentDbContext>().Context.Entry(entity);
        if (entry.State == EntityState.Detached)
            throw new ArgumentException($"The context does not track this {typeof(TEntity).Name}, so nobody knows its old values.", nameof(entity));
        var hidden = withoutValues?.ToHashSet() ?? [];
        return
        [
            .. fields.Union(hidden).Select(name => (Property: entry.Property(name), Change: changeOf(entry, name)))
                .Where(f => !f.Property.Metadata.GetValueComparer().Equals(f.Change.Old, f.Change.New))
                .Select(f => hidden.Contains(f.Change.Field) ? AuditChange.WithoutValues(f.Change.Field) : f.Change)
        ];
    }

    private static AuditChange changeOf(EntityEntry entry, string name)
    {
        var property = entry.Property(name);
        return new AuditChange(name, entry.State == EntityState.Added ? null : property.OriginalValue,
            entry.State == EntityState.Deleted ? null : property.CurrentValue);
    }
}
