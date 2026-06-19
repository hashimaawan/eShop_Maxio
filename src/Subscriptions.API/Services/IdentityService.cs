using Microsoft.AspNetCore.Http;

namespace eShop.Subscriptions.API.Services;

public interface IIdentityService
{
    /// <summary>The eShop user id taken from the JWT <c>sub</c> claim. Null when unauthenticated.</summary>
    string? GetUserIdentity();

    string? GetUserName();

    string? GetUserEmail();

    /// <summary>True when the caller carries the admin role (placeholder gate, see plan §9).</summary>
    bool IsAdmin();
}

public sealed class IdentityService(IHttpContextAccessor context) : IIdentityService
{
    public string? GetUserIdentity()
        => context.HttpContext?.User.FindFirst("sub")?.Value;

    public string? GetUserName()
        => context.HttpContext?.User.Identity?.Name
           ?? context.HttpContext?.User.FindFirst("name")?.Value;

    public string? GetUserEmail()
        => context.HttpContext?.User.FindFirst("email")?.Value;

    public bool IsAdmin()
    {
        var user = context.HttpContext?.User;
        return user?.IsInRole("admin") == true
            || user?.FindFirst("role")?.Value == "admin";
    }
}
