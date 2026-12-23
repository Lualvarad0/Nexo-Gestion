using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Settings;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class SettingsEndpoints
{
    public static RouteGroupBuilder MapSettings(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/settings").WithTags("Configuración");
        CompanyConfiguration.Map(g);
        const Module m = Module.Settings;

        g.MapGet("/", (IHandler<GetCompanySettingsQuery, CompanySettingsDto> h, CancellationToken ct) => h.Run(new GetCompanySettingsQuery(), ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.View);
        g.MapGet("/print-profile", (IHandler<GetPrintProfileQuery, PrintProfile> h, CancellationToken ct) => h.Run(new GetPrintProfileQuery(), ct))
            .RequireAuthorization(NexoPolicies.CompanyMember);
        var technical = g.MapGroup("").RequireAuthorization(NexoPolicies.CompanyAdministrator);
        technical.MapPut("/pickup-reminder", (SetPickupReminderCommand body, IHandler<SetPickupReminderCommand, PrintProfile> h, CancellationToken ct) =>
            h.Run(body, ct));
        technical.MapPut("/service-payments", (SetServicePaymentsCommand body, IHandler<SetServicePaymentsCommand, PrintProfile> h, CancellationToken ct) =>
            h.Run(body, ct));
        technical.MapPut("/technical", (SetTechnicalSettingsCommand body, IHandler<SetTechnicalSettingsCommand, PrintProfile> h, CancellationToken ct) =>
            h.Run(body, ct));
        g.MapPut("/company", (UpdateCompanyIdentityCommand body, IHandler<UpdateCompanyIdentityCommand, CompanySettingsDto> h, CancellationToken ct) =>
            h.Run(body, ct)).RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/logo", (SetCompanyLogoCommand body, IHandler<SetCompanyLogoCommand, CompanySettingsDto> h, CancellationToken ct) => h.Run(body, ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        g.MapDelete("/logo", (IHandler<RemoveCompanyLogoCommand, CompanySettingsDto> h, CancellationToken ct) => h.Run(new RemoveCompanyLogoCommand(), ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/modules", (SetCompanyModulesCommand body, IHandler<SetCompanyModulesCommand, CompanySettingsDto> h, CancellationToken ct) => h.Run(body, ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/data-sources", (SetDataSourcesCommand body, IHandler<SetDataSourcesCommand, CompanySettingsDto> h, CancellationToken ct) => h.Run(body, ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        g.MapPut("/service-ticket", (SetServiceTicketCommand body, IHandler<SetServiceTicketCommand, CompanySettingsDto> h, CancellationToken ct) =>
            h.Run(body, ct)).RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/import/customers", (ImportCustomersCommand body, IHandler<ImportCustomersCommand, ImportResult> h, CancellationToken ct) => h.Run(body, ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/import/products", (ImportProductsCommand body, IHandler<ImportProductsCommand, ImportResult> h, CancellationToken ct) => h.Run(body, ct))
            .RequireAuthorization(NexoPolicies.CompanyAdministrator).RequirePermission(m, PermissionAction.Edit);
        var service = api.MapGroup("/configuracion/servicio").WithTags("Configuración");
        service.MapGet("", (IHandler<GetCompanySettingsQuery, CompanySettingsDto> h, CancellationToken ct) =>
            h.Run(new GetCompanySettingsQuery(), ct)).RequireAuthorization(NexoPolicies.CompanyAdministrator);
        service.MapPut("", (SetTechnicalSettingsCommand body, IHandler<SetTechnicalSettingsCommand, PrintProfile> h, CancellationToken ct) =>
            h.Run(body, ct)).RequireAuthorization(NexoPolicies.CompanyAdministrator);
        service.MapGet("/publica", async (IHandler<GetPrintProfileQuery, PrintProfile> h, CancellationToken ct) =>
        {
            var profile = await h.Handle(new GetPrintProfileQuery(), ct);
            return profile.IsSuccess
                ? Results.Ok(new
                {
                    diasEntregaPorDefecto = profile.Value.Technical.DefaultDeliveryDays,
                    umbralAmbarDias = profile.Value.Technical.BoardAmberDays,
                    umbralRojoDias = profile.Value.Technical.BoardRedDays,
                    garantiaDiasPorDefecto = profile.Value.Technical.WarrantyDays,
                    permiteRepararSinAprobacion = profile.Value.Technical.RepairWithoutApproval,
                    formasPago = profile.Value.Technical.PaymentMethods ?? [],
                })
                : profile.ToHttp();
        }).RequireAuthorization(NexoPolicies.CompanyMember);
        return api;
    }
}
