using Microsoft.AspNetCore.Authorization;
using Nexo.Application.Common;
using Nexo.Application.Search;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class SearchEndpoints
{
    public static void MapGlobalSearch(this WebApplication app)
    {
        app.MapGet("/api/busqueda", SearchAsync)
            .WithTags("Búsqueda").RequireAuthorization(NexoPolicies.CompanyMember);
    }

    private static async Task<IResult> SearchAsync(string? q, string? tipo, GlobalSearch search,
        HttpContext http, IAuthorizationService authorization, ICurrentUser currentUser, CancellationToken ct)
    {
        var term = q?.Trim() ?? "";
        var type = tipo ?? "todo";
        if (term.Length > 120 || type is not ("todo" or "clientes" or "ordenes" or "inventario" or "equipos" or "visitas"))
            return Results.BadRequest();
        if (term.Length == 0) return Results.Ok(new SearchResponse([], false));

        async Task<bool> CanView(Module module) => (await authorization.AuthorizeAsync(
            http.User, null, new PermissionRequirement(module, PermissionAction.View))).Succeeded;

        var customers = await CanView(Module.Customers);
        var service = await CanView(Module.Service);
        var inventory = await CanView(Module.Inventory);
        var visits = service || await CanView(Module.Visits);
        return Results.Ok(await search.FindAsync(term, type, customers,
            service && currentUser.Role == CompanyRole.Technician, service, inventory, visits, ct));
    }
}
