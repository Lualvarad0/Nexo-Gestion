using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Customers;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;

namespace Nexo.Api.Modules;

public static class CustomerEndpoints
{
    public static RouteGroupBuilder MapCustomers(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/customers").WithTags("Clientes");
        const Module m = Module.Customers;
        static bool CanComplete(ICurrentUser user) => user.HasPermission(Module.Service, PermissionAction.Deliver) ||
            user.HasPermission(Module.Sales, PermissionAction.Create);
        g.MapPost("/{id:guid}/whatsapp-consent", async (Guid id, ConsentAnswer body, CustomerProfiles profiles, CancellationToken ct) =>
            (await profiles.Answer(id, body, ct)).ToHttp()).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/quick", async (QuickCustomer body, CustomerProfiles profiles, ICurrentUser user, CancellationToken ct) =>
        {
            if(!user.HasPermission(m, PermissionAction.Create) && !user.HasPermission(Module.Service, PermissionAction.Create)
                && !user.HasPermission(Module.Visits, PermissionAction.Create) && !user.HasPermission(Module.Sales, PermissionAction.Create))
                return Results.Forbid();
            return (await profiles.Quick(body,ct)).ToHttp();
        }).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapGet("/{id:guid}/missing", async (Guid id, CustomerProfiles profiles, ICurrentUser user, CancellationToken ct) =>
            CanComplete(user) ? (await profiles.Missing(id,ct)).ToHttp() : Results.Forbid()).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapPost("/{id:guid}/missing", async (Guid id, CompleteCustomer body, CustomerProfiles profiles, ICurrentUser user, CancellationToken ct) =>
            CanComplete(user) ? (await profiles.Complete(id,body,ct)).ToHttp() : Results.Forbid()).RequireAuthorization(NexoPolicies.CompanyMember);
        g.MapGet("/sellers", (CustomerProfiles profiles, CancellationToken ct) => profiles.Sellers(ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/{id:guid}/profile", async (Guid id, CustomerProfiles profiles, CancellationToken ct) =>
            (await profiles.Get(id, ct)).ToHttp()).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/profile", async (ProfileData body, CustomerProfiles profiles, CancellationToken ct) =>
            (await profiles.Save(null, body, ct)).ToHttp()).RequirePermission(m, PermissionAction.Create);
        g.MapPut("/{id:guid}/profile", async (Guid id, ProfileData body, CustomerProfiles profiles, CancellationToken ct) =>
            (await profiles.Save(id, body, ct)).ToHttp()).RequirePermission(m, PermissionAction.Edit);

        g.MapGet("/", (string? search, PersonType? personType, CompanySize? size, string? relationship, CustomerSegment? segment,
                IHandler<ListCustomersQuery, IReadOnlyList<CustomerListItem>> h, CancellationToken ct) =>
            h.Run(new ListCustomersQuery(search, personType, size, relationship, segment), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/summary", (string? relationship, PersonType? personType, IHandler<CustomersSummaryQuery, CustomersSummary> h, CancellationToken ct) =>
            h.Run(new CustomersSummaryQuery(relationship, personType), ct)).RequirePermission(m, PermissionAction.View);
        g.MapGet("/segments", (IHandler<CustomerSegmentsQuery, CustomerSegments> h, CancellationToken ct) => h.Run(new CustomerSegmentsQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/relationships", (IHandler<ListRelationshipsQuery, IReadOnlyList<string>> h, CancellationToken ct) =>
            h.Run(new ListRelationshipsQuery(), ct)).RequirePermission(m, PermissionAction.View);
        g.MapPost("/relationships", (AddRelationshipCommand body, IHandler<AddRelationshipCommand, Done> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Edit);
        g.MapGet("/{id:guid}", (Guid id, IHandler<GetCustomerQuery, CustomerDetail> h, CancellationToken ct) => h.Run(new GetCustomerQuery(id), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapPost("/", (SaveCustomerCommand body, IHandler<SaveCustomerCommand, CustomerListItem> h, CancellationToken ct) =>
            h.Run(body with { Id = null }, ct)).RequirePermission(m, PermissionAction.Create);
        g.MapPut("/{id:guid}", (Guid id, SaveCustomerCommand body, IHandler<SaveCustomerCommand, CustomerListItem> h, CancellationToken ct) =>
            h.Run(body with { Id = id }, ct)).RequirePermission(m, PermissionAction.Edit);
        g.MapPost("/{id:guid}/notes", (Guid id, AddCustomerNoteCommand body, IHandler<AddCustomerNoteCommand, Done> h, CancellationToken ct) =>
            h.Run(body with { CustomerId = id }, ct)).RequirePermission(m, PermissionAction.Edit);

        g.MapGet("/people", (IHandler<ListPeopleQuery, IReadOnlyList<PersonItem>> h, CancellationToken ct) => h.Run(new ListPeopleQuery(), ct))
            .RequirePermission(m, PermissionAction.View);
        g.MapGet("/follow-ups", (Guid? customerId, bool? pendingOnly, IHandler<ListFollowUpsQuery, IReadOnlyList<FollowUpDto>> h, CancellationToken ct) =>
            h.Run(new ListFollowUpsQuery(customerId, pendingOnly ?? false), ct)).RequirePermission(m, PermissionAction.View);
        g.MapPost("/follow-ups", (CreateFollowUpCommand body, IHandler<CreateFollowUpCommand, Done> h, CancellationToken ct) => h.Run(body, ct))
            .RequirePermission(m, PermissionAction.Create);
        g.MapPost("/follow-ups/{id:guid}/complete", (Guid id, IHandler<CompleteFollowUpCommand, Done> h, CancellationToken ct) =>
            h.Run(new CompleteFollowUpCommand(id), ct)).RequirePermission(m, PermissionAction.Edit);
        return api;
    }
}
