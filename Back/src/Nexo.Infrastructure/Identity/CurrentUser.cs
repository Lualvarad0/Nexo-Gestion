using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Nexo.Application.Common;
using Nexo.Domain.Identity;

namespace Nexo.Infrastructure.Identity;

/// <summary>Usuario y empresa activa de la petición HTTP, leídos de los claims del access token.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser, ITenantContext
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user : null;

    private Guid? GuidClaim(string type) => Guid.TryParse(Principal?.FindFirstValue(type), out var id) ? id : null;

    public Guid? UserId => GuidClaim(NexoClaims.Subject);
    public Guid? SessionId => GuidClaim(NexoClaims.SessionId);
    public Guid? CompanyId => GuidClaim(NexoClaims.CompanyId);
    public string Name => Principal?.FindFirstValue(NexoClaims.Name) ?? "Sistema";
    public bool IsPlatformAdmin => Principal?.FindFirstValue(NexoClaims.PlatformAdmin) == "true";
    public bool IsSupportSession => Principal?.FindFirstValue(NexoClaims.SupportGrant) is not null;

    internal const string PermissionsClaim = "nexo_permissions";

    public bool HasPermission(Module module, PermissionAction action) =>
        HasPermission(Principal, module, action);

    internal static bool HasPermission(ClaimsPrincipal? principal, Module module, PermissionAction action)
    {
        if (principal?.HasClaim("nexo_count_only", "true") == true)
            return module == Module.Inventory && action is PermissionAction.View or PermissionAction.Edit;
        if (principal?.FindFirstValue(NexoClaims.SupportGrant) is not null)
            return RolePermissions.SupportHas(module, action);
        if (principal?.FindFirstValue(PermissionsClaim) is { } permissions)
            return permissions.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains($"{module}.{action}", StringComparer.Ordinal);
        return Enum.TryParse<CompanyRole>(principal?.FindFirstValue(NexoClaims.Role), out var role) &&
            RolePermissions.Has(role, module, action);
    }

    public CompanyRole? Role =>
        Enum.TryParse<CompanyRole>(Principal?.FindFirstValue(NexoClaims.Role), out var role) ? role : null;
}
