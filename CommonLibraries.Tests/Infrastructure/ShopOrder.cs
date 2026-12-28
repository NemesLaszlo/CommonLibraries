namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A row that stays without its account. The database knows nothing of the connection.</summary>
public class ShopOrder : DbModel<ShopOrder>
{
    public Guid Id { get; set; }

    public Guid? AccountId { get; set; }
}
