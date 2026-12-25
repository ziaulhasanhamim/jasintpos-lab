using JASIntStoreManagement.Shared.DTOs;

namespace JASIntStoreManagement.Shared.Security;

public static class AuthUserExtensions
{
    public static bool HasPolicy(this AuthUserResponse user, string policy) =>
        user.Roles.Contains(AppRoles.Admin, StringComparer.OrdinalIgnoreCase)
        || user.Policies.Contains(policy, StringComparer.OrdinalIgnoreCase);
}
