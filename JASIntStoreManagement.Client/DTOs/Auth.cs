using System.ComponentModel.DataAnnotations;

namespace JASIntStoreManagement.Client.DTOs;

public sealed class LoginRequest
{
    [Required, StringLength(256)]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; } = true;
}

public sealed record AuthUserResponse(
    int UserId,
    string Username,
    string[] Roles,
    string[] Policies,
    int? DefaultLocationId,
    string StoreName,
    string StoreSubtitle,
    string CurrencyCode,
    bool MustChangePassword);

public sealed record VoidSaleRequest(string Reason, string ExpectedRevision);

public sealed record SelectLocationRequest(int LocationId);
