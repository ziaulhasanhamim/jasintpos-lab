using Microsoft.AspNetCore.Identity;

namespace JASIntStoreManagement.Persistence.Entities;

public sealed class User : IdentityUser<int>
{
    public bool MustChangePassword { get; set; }
    public int? CashLocationId { get; set; }
    public StockLocation? CashLocation { get; set; }
    public string? TimeZoneId { get; set; }
}
