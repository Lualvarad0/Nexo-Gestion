using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Nexo.Domain.Identity;

namespace Nexo.Infrastructure.Identity;

public sealed record PermissionRequirement(Module Module, PermissionAction Action) : IAuthorizationRequirement;

/// <summary>Exige un permiso módulo × acción en la empresa activa. Ej.: <c>[HasPermission(Module.Inventory, PermissionAction.Create)]</c>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute(Module module, PermissionAction action) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public Module Module { get; } = module;
    public PermissionAction Action { get; } = action;

    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(Module, Action)];
}

internal sealed class PermissionHandler(CompanyModules modules) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var user = context.User;
        if (!Guid.TryParse(user.FindFirstValue(NexoClaims.CompanyId), out var companyId)) return;

        var allowed = HttpCurrentUser.HasPermission(user, requirement.Module, requirement.Action);
        // Un módulo que la empresa desactivó en Configuración no responde, aunque el rol lo permita.
        if (allowed && await modules.UsesAsync(companyId, requirement.Module, CancellationToken.None)) context.Succeed(requirement);
    }
}

public static class PermissionEndpointExtensions
{
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, Module module, PermissionAction action)
        where TBuilder : IEndpointConventionBuilder =>
        builder.RequireAuthorization(new HasPermissionAttribute(module, action));
}
