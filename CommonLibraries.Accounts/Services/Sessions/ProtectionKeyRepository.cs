using System.Xml.Linq;
using CommonLibraries.Accounts.Models.Sessions;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CommonLibraries.Accounts.Services.Sessions;

/// <summary>Stores the keys of Data Protection in the database, for all servers. Data Protection has no asynchronous calls.</summary>
internal sealed class ProtectionKeyRepository(IServiceScopeFactory scopes) : IXmlRepository
{
    private const string FirstKey = "first";

    private volatile bool _empty;

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var scope = scopes.CreateScope();
        var keys = scope.ServiceProvider.GetRequiredService<IAccountsDbContext>().AccountProtectionKeys.Select(k => k.Xml).ToArray();
        _empty = keys.Length == 0;
        return [.. keys.Select(XElement.Parse)];
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAccountsDbContext>();
        // A server that found no keys makes one and uses it at once, before other servers could read it. So the first key has a
        // fixed name, and only one server can add it.
        var id = _empty ? FirstKey : friendlyName;
        db.AccountProtectionKeys.Add(new AccountProtectionKey { Id = id, Xml = element.ToString(SaveOptions.DisableFormatting) });
        try
        {
            db.SaveChanges();
        }
        catch (DbUpdateException ex) when (id == FirstKey && ex.IsUniqueViolation())
        {
            // Another server was faster. Data Protection reads the keys again after this, and finds the other one.
        }
    }
}
