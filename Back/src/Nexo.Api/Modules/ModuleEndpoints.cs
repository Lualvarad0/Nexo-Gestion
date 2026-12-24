using Nexo.Api.Common;
using Nexo.Api.Modules.PlatformSettings;
using Nexo.Api.Identity;
using Nexo.Application.Catalog;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Application.Platform;
using Nexo.Application.Service;
using Nexo.Application.Tools;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class CatalogEndpoints
{
    public static RouteGroupBuilder MapCatalog(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/catalog/products").WithTags("Catálogo");

        g.MapGet("/", (string? search, string? category, string? supplier, string? source, string? sort, bool? desc, int? page, int? pageSize,
                IHandler<ListProductsQuery, ProductListResult> h, CancellationToken ct) =>
            h.Run(new ListProductsQuery(search, category, supplier, source, sort, desc ?? false, page ?? 1, pageSize ?? 20), ct))
            .RequirePermission(Module.Inventory, PermissionAction.View);
        g.MapGet("/{id:guid}", (Guid id, IHandler<GetProductQuery, ProductDto> h, CancellationToken ct) => h.Run(new GetProductQuery(id), ct))
            .RequirePermission(Module.Inventory, PermissionAction.View);
        g.MapPost("/", async (SaveProductCommand body, IHandler<SaveProductCommand, ProductDto> h, CancellationToken ct) =>
            {
                var result = await h.Handle(body with { Id = null }, ct);
                return result.IsSuccess ? TypedResults.Created($"/api/v1/catalog/products/{result.Value.Id}", result.Value) : result.Error!.ToProblem();
            })
            .RequirePermission(Module.Inventory, PermissionAction.Create);
        g.MapPut("/{id:guid}", (Guid id, SaveProductCommand body, IHandler<SaveProductCommand, ProductDto> h, CancellationToken ct) =>
                h.Run(body with { Id = id }, ct))
            .RequirePermission(Module.Inventory, PermissionAction.Edit);
        g.MapDelete("/{id:guid}", (Guid id, IHandler<DeleteProductCommand, Done> h, CancellationToken ct) => h.Run(new DeleteProductCommand(id), ct))
            .RequirePermission(Module.Inventory, PermissionAction.Delete);
        return api;
    }
}

public static class ServiceEndpoints
{
    public static RouteGroupBuilder MapService(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/service").WithTags("Servicio técnico");
        const Module m = Module.Service;

        var contacts = g.MapGroup("/customers").RequirePermission(m, PermissionAction.View)
            .RequireAuthorization(policy => policy.RequireRole(nameof(CompanyRole.Technician)));
        contacts.MapGet("", (string? search, IHandler<ListServiceCustomersQuery, IReadOnlyList<ServiceCustomer>> h, CancellationToken ct) =>
            h.Run(new ListServiceCustomersQuery(search), ct));
        contacts.MapGet("/{id:guid}", (Guid id, IHandler<GetServiceCustomerQuery, ServiceCustomerHistory> h, CancellationToken ct) =>
            h.Run(new GetServiceCustomerQuery(id), ct));
        contacts.MapPost("/import", (ImportServiceCustomersCommand body, IHandler<ImportServiceCustomersCommand, Nexo.Application.Settings.ImportResult> h, CancellationToken ct) =>
            h.Run(body, ct)).RequirePermission(m, PermissionAction.Create);

        g.MapGet("/summary", (IHandler<GetServiceSummaryQuery, ServiceSummary> h, CancellationToken ct) => h.Run(new GetServiceSummaryQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/form-options", (IHandler<ServiceFormOptionsQuery, ServiceFormOptions> h, CancellationToken ct) =>
                h.Run(new ServiceFormOptionsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/orders", (string? search, ServiceOrderStatus? status, Guid? technicianId, bool? mine, string? serial,
                IHandler<ListServiceOrdersQuery, IReadOnlyList<ServiceOrderListItem>> h, CancellationToken ct) =>
            h.Run(new ListServiceOrdersQuery(search, status, technicianId, mine ?? false, serial), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/orders/{id:guid}", (Guid id, IHandler<GetServiceOrderQuery, ServiceOrderDetail> h, CancellationToken ct) =>
                h.Run(new GetServiceOrderQuery(id), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/orders", (ReceiveEquipmentCommand body, IHandler<ReceiveEquipmentCommand, ServiceOrderListItem> h, CancellationToken ct) =>
                h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPut("/orders/{id:guid}/schedule", (Guid id, ScheduleOrder body, IHandler<ScheduleOrder, Done> h, CancellationToken ct) =>
            h.Run(body with { OrderId = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/orders/{id:guid}/work", (Guid id, UpdateServiceWorkCommand body, IHandler<UpdateServiceWorkCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id }, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/advance", (Guid id, AdvanceServiceOrderCommand body, IHandler<AdvanceServiceOrderCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id }, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/calls", (Guid id, AddServiceNoteCommand body, IHandler<AddServiceNoteCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id, Call = true }, ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/orders/{id:guid}/notes", (Guid id, AddServiceNoteCommand body, IHandler<AddServiceNoteCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id }, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/approval-reminder",
            (Guid id, IConfiguration config, IHandler<SendApprovalReminderCommand, Done> h, CancellationToken ct) =>
                h.Run(new SendApprovalReminderCommand(id, config["App:PublicUrl"]!), ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/pickup-reminder", (Guid id, IHandler<SendServicePickupReminderCommand, Done> h, CancellationToken ct) =>
            h.Run(new SendServicePickupReminderCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/parts", (Guid id, AddServicePartCommand body, IHandler<AddServicePartCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id }, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/attachments", (Guid id, AddServiceAttachmentCommand body, IHandler<AddServiceAttachmentCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id }, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/orders/{id:guid}/checks/{key}", (Guid id, string key, SetServiceCheckCommand body, IHandler<SetServiceCheckCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id, Key = key }, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/orders/{id:guid}/deliver", (Guid id, DeliverServiceOrderCommand body, IHandler<DeliverServiceOrderCommand, Done> h,
                CancellationToken ct) => h.Run(body with { OrderId = id }, ct))
            .RequirePermission(m, PermissionAction.Deliver);
        return api;
    }
}

public static class ToolEndpoints
{
    public static RouteGroupBuilder MapTools(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/tools").WithTags("Herramientas");
        g.MapGet("", (ToolStatus? status, string? type, bool? mine, IHandler<ListToolsQuery, IReadOnlyList<ToolDto>> h,
                CancellationToken ct) => h.Run(new ListToolsQuery(status, type, mine ?? false), ct))
            .RequirePermission(Module.Tools, PermissionAction.View);
        g.MapGet("/people", (IHandler<ToolPeopleQuery, IReadOnlyList<ToolPerson>> h, CancellationToken ct) =>
            h.Run(new ToolPeopleQuery(), ct)).RequirePermission(Module.Tools, PermissionAction.View);
        g.MapGet("/repair-stock", (IHandler<RepairStockQuery, IReadOnlyList<RepairStockItem>> h, CancellationToken ct) =>
            h.Run(new RepairStockQuery(), ct)).RequirePermission(Module.Service, PermissionAction.View)
            .RequirePermission(Module.Tools, PermissionAction.View);
        g.MapPost("", (SaveToolCommand body, IHandler<SaveToolCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { Id = null }, ct)).RequirePermission(Module.Tools, PermissionAction.Create);
        g.MapPut("/{id:guid}", (Guid id, SaveToolCommand body, IHandler<SaveToolCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { Id = id }, ct)).RequirePermission(Module.Tools, PermissionAction.Edit);
        g.MapDelete("/{id:guid}", (Guid id, IHandler<DeleteToolCommand, Done> h, CancellationToken ct) =>
            h.Run(new DeleteToolCommand(id), ct)).RequirePermission(Module.Tools, PermissionAction.Delete);
        return api;
    }
}

public static class PlatformEndpoints
{
    public static RouteGroupBuilder MapPlatform(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/platform").WithTags("Plataforma").RequireAuthorization(NexoPolicies.PlatformAdmin);
        g.MapPlatformTeam();
        g.MapPlatformSystem();
        g.MapPlatformAttention();
        g.MapEmailTemplates();
        g.MapPlans();
        api.MapEmailTracking();
        g.MapPlatformSettings();
        PlatformAlerts.Map(g);
        api.MapBackupNotice();
        api.MapPublicBrand();

        g.MapGet("/summary", (string? periodo, IHandler<GetPlatformSummaryQuery, PlatformSummary> h, CancellationToken ct) =>
            h.Run(new GetPlatformSummaryQuery(periodo ?? "7d"), ct));
        g.MapGet("/dashboard", (IHandler<GetPlatformDashboardQuery, PlatformDashboard> h, CancellationToken ct) =>
            h.Run(new GetPlatformDashboardQuery(), ct));
        g.MapGet("/companies", (string? search, CompanyStatus? status, DateOnly? createdFrom, bool? includeTestSpaces,
                IHandler<ListCompaniesQuery, IReadOnlyList<CompanyListItem>> h, CancellationToken ct) =>
            h.Run(new ListCompaniesQuery(search, status, createdFrom, includeTestSpaces ?? false), ct));
        g.MapGet("/companies/directory", (string? search, CompanyStatus? status, DateOnly? createdFrom, bool includeTestSpaces,
                int page, int size, string? sort, IHandler<ListCompanyDirectoryQuery, PlatformCompanyDirectory> h, CancellationToken ct) =>
            h.Run(new ListCompanyDirectoryQuery(search, status, createdFrom, includeTestSpaces, page, size, sort ?? "recent"), ct));
        g.MapGet("/email-check", (string email, IHandler<EmailCheckQuery, EmailCheck> h, CancellationToken ct) =>
            h.Run(new EmailCheckQuery(email), ct));
        g.MapGet("/companies/slug-availability", (string slug, IHandler<SlugAvailabilityQuery, SlugAvailability> h, CancellationToken ct) =>
            h.Run(new SlugAvailabilityQuery(slug), ct));
        g.MapGet("/companies/{id:guid}", (Guid id, IHandler<GetCompanyQuery, CompanyListItem> h, CancellationToken ct) =>
            h.Run(new GetCompanyQuery(id), ct));
        g.MapPost("/companies", (CreateCompanyCommand body, IHandler<CreateCompanyCommand, CompanyListItem> h, CancellationToken ct) =>
            h.Run(body, ct));
        g.MapPut("/companies/{id:guid}", (Guid id, UpdateCompanyCommand body, IHandler<UpdateCompanyCommand, CompanyListItem> h,
            CancellationToken ct) => h.Run(body with { Id = id }, ct));
        g.MapPost("/companies/{id:guid}/suspend", (Guid id, SuspendCompanyCommand body, IHandler<SuspendCompanyCommand, Done> h,
            CancellationToken ct) => h.Run(body with { Id = id }, ct)).RequireRecentPassword();
        g.MapPost("/companies/{id:guid}/reactivate", (Guid id, ReactivateCompanyCommand body, IHandler<ReactivateCompanyCommand, Done> h,
            CancellationToken ct) => h.Run(body with { Id = id }, ct));
        g.MapPost("/companies/{id:guid}/activate", (Guid id, IHandler<ActivateCompanyCommand, Done> h, CancellationToken ct) =>
            h.Run(new ActivateCompanyCommand(id), ct));
        g.MapPost("/companies/{id:guid}/owner-invitation", (Guid id, SendOwnerInvitationCommand body,
            IHandler<SendOwnerInvitationCommand, CompanyListItem> h, CancellationToken ct) => h.Run(body with { CompanyId = id }, ct));
        g.MapDelete("/companies/{id:guid}/owner-invitation", (Guid id, IHandler<RevokeOwnerInvitationCommand, Done> h, CancellationToken ct) =>
            h.Run(new RevokeOwnerInvitationCommand(id), ct));
        g.MapPost("/companies/{id:guid}/support-access", async (Guid id, StartSupportAccessCommand body, HttpContext http,
                IHandler<StartSupportAccessCommand, AuthResult> h, CancellationToken ct) =>
            AuthEndpoints.Respond(await h.Handle(body with { CompanyId = id, Client = AuthEndpoints.Client(http) }, ct), http)).RequireRecentPassword();
        g.MapGet("/audit", (string? search, AuditCategory? category, Guid? companyId, IHandler<ListAuditQuery, IReadOnlyList<AuditEntryDto>> h,
            CancellationToken ct) => h.Run(new ListAuditQuery(search, category, companyId), ct));
        return api;
    }
}
