using Nexo.Domain.Catalog;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;

namespace Nexo.Domain.Tests;

public sealed class CardPricingTests
{
    [Theory]
    [InlineData(100, 6, 106)]
    [InlineData(849, 6, 899.94)]
    [InlineData(14, 6, 14.84)]
    [InlineData(0.25, 6, 0.27)]
    public void Card_price_is_cash_plus_company_surcharge_rounded_to_cents(decimal cash, decimal percent, decimal expected) =>
        Assert.Equal(expected, CardPricing.Calculate(cash, percent));

    [Fact]
    public void Manual_card_price_wins_over_rule()
    {
        var product = Product.Create("eps-l3250", "Impresora", "Impresoras", "Tecnomega", 158, 215, 229, true, 5);
        Assert.Equal("EPS-L3250", product.Code);
        Assert.Equal(229m, product.EffectiveCardPrice(6));
        product.Update("EPS-L3250", "Impresora", "Impresoras", "Tecnomega", 158, 215, null, true, 5);
        Assert.Equal(227.90m, product.EffectiveCardPrice(6));
    }
}

public sealed class RolePermissionTests
{
    [Fact]
    public void Technician_manages_tools_but_has_no_inventory_catalog()
    {
        Assert.True(RolePermissions.Has(CompanyRole.Technician, Module.Service, PermissionAction.Edit));
        Assert.True(RolePermissions.Has(CompanyRole.Technician, Module.Tools, PermissionAction.View));
        Assert.True(RolePermissions.Has(CompanyRole.Technician, Module.Tools, PermissionAction.Create));
        Assert.True(RolePermissions.Has(CompanyRole.Technician, Module.Tools, PermissionAction.Edit));
        Assert.True(RolePermissions.Has(CompanyRole.Technician, Module.Tools, PermissionAction.Delete));
        Assert.False(RolePermissions.Has(CompanyRole.Technician, Module.Inventory, PermissionAction.View));
    }

    [Fact]
    public void General_manager_cannot_delete_and_support_is_read_only()
    {
        Assert.True(RolePermissions.Has(CompanyRole.GeneralManager, Module.Inventory, PermissionAction.Create));
        Assert.False(RolePermissions.Has(CompanyRole.GeneralManager, Module.Inventory, PermissionAction.Delete));
        Assert.True(RolePermissions.SupportHas(Module.Sales, PermissionAction.View));
        Assert.False(RolePermissions.SupportHas(Module.Sales, PermissionAction.Create));
        Assert.Contains("Service.View", RolePermissions.Flatten(CompanyRole.Technician));
    }
}

public sealed class CompanyTests
{
    [Fact]
    public void Slug_suggestion_removes_accents_and_symbols()
    {
        Assert.Equal("ws-optica-vision-clara", Company.SuggestSlug("Óptica Visión Clara"));
        Assert.True(Company.Create("X", "X S.A.", "Mal Slug", "A", "a@b.ec", "Ecuador", InventoryMode.OwnLocations).IsFailure);
    }

    [Theory]
    [InlineData("Prueba E2E abc", "ws-prueba-e2e-abc", true)]
    [InlineData("Ferreteria de prueba", "ws-ferreteria-e2e-abc", true)]
    [InlineData("TecnoSur", "ws-tecnosur", false)]
    public void Test_spaces_are_marked_from_their_reserved_identifier(string name, string slug, bool expected)
    {
        var company = Company.Create(name, name, slug, "Persona", "persona@example.ec", "Ecuador", InventoryMode.OwnLocations).Value;
        Assert.Equal(expected, company.IsTest);
    }

    [Fact]
    public void Suspension_requires_reason_and_reactivation_requires_suspension()
    {
        var company = Company.Create("Agro", "Agro S.A.", "ws-agro", "Ana", "ana@agro.ec", "Ecuador", InventoryMode.Mixed).Value;
        Assert.True(company.Reactivate(null).IsFailure);
        var today = new DateOnly(2026, 12, 23);
        Assert.Equal("company.without_plan", company.Activate(today).Error!.Code);
        company.AssignPlan(Plan.Create(PlanKeys.Basic, 1, Plan.Defaults[0].Content).Value, Subscription.Trial(today.AddDays(-10), PlanEnd.NotifyMe, "Piloto", DateTimeOffset.UnixEpoch));
        Assert.True(company.Activate(today).IsSuccess);
        Assert.Equal(today.AddDays(Subscription.TrialDays), company.Subscription!.Until);
        Assert.True(company.Suspend(" ").IsFailure);
        Assert.True(company.Suspend("Falta de pago").IsSuccess);
        Assert.Equal(CompanyStatus.Suspended, company.Status);
        Assert.True(company.Reactivate("Pago regularizado").IsSuccess);
        Assert.Equal(CompanyStatus.Active, company.Status);
    }
}

public sealed class InvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Invitation_is_single_use_and_expires_after_seven_days()
    {
        var invitation = Invitation.Create(Guid.NewGuid(), InvitationKind.Owner, "Ana@Agro.ec", "Ana", CompanyRole.CompanyOwner, [], "hash", Now, null);
        Assert.Equal("ana@agro.ec", invitation.Email);
        Assert.True(invitation.Accept(Guid.NewGuid(), Now.AddDays(1)).IsSuccess);
        Assert.Equal("invitation.already_accepted", invitation.Accept(Guid.NewGuid(), Now.AddDays(2)).Error!.Code);

        var late = Invitation.Create(Guid.NewGuid(), InvitationKind.Member, "b@x.ec", "B", CompanyRole.Sales, [], "h2", Now, null);
        Assert.Equal(InvitationStatus.Expired, late.EffectiveStatus(Now.AddDays(8)));
        Assert.True(late.ExpireIfDue(Now.AddDays(8)));
        Assert.Equal("invitation.expired", late.Accept(Guid.NewGuid(), Now.AddDays(8)).Error!.Code);
    }

    [Fact]
    public void Support_grant_needs_reason_and_extends_up_to_the_maximum()
    {
        Assert.True(SupportAccessGrant.Start(Guid.NewGuid(), Guid.NewGuid(), "", null, TimeSpan.FromMinutes(30), Now).IsFailure);
        Assert.True(SupportAccessGrant.Start(Guid.NewGuid(), Guid.NewGuid(), "Ticket", null, TimeSpan.Zero, Now).IsFailure);
        var grant = SupportAccessGrant.Start(Guid.NewGuid(), Guid.NewGuid(), "Ticket #1", "#1", TimeSpan.FromHours(1), Now).Value;
        Assert.True(grant.IsActive(Now.AddMinutes(59)));
        Assert.False(grant.IsActive(Now.AddMinutes(61)));
        Assert.False(grant.AllowWrites);

        var (step, maximum) = (TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(80));
        Assert.True(grant.Extend(step, maximum, Now.AddMinutes(50)).IsSuccess);
        Assert.Equal(Now.AddMinutes(75), grant.ExpiresAt);
        Assert.Equal(15, grant.ExtendedMinutes);
        Assert.Equal("support.maximum", grant.Extend(step, maximum, Now.AddMinutes(70)).Error!.Code);
        Assert.Equal("support.ended", grant.Extend(step, maximum, Now.AddMinutes(76)).Error!.Code);
    }
}

public sealed class ServiceOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tech = Guid.NewGuid();

    [Fact]
    public void Quote_keeps_approved_snapshot_and_rotates_link_on_revision()
    {
        var order = NewOrder();
        Assert.True(order.SendQuote(15, "", Now).IsFailure);
        order.AddBudgetLine(Nexo.Domain.Inventory.OrderMaterial.BudgetLine(order.CompanyId, order.Id, true, "Revisión", 1, 0));
        Assert.True(order.SendQuote(15, "", Now).IsFailure);
        order.AddBudgetLine(Nexo.Domain.Inventory.OrderMaterial.BudgetLine(order.CompanyId, order.Id, false, "Conector", 2, 5.55m));
        order.SetReceptionTerms(20, 3, "Efectivo", null);
        Assert.True(order.SendQuote(15, "", Now).IsSuccess);
        var token = order.QuoteToken;
        order.DecideBoardQuote(true, Now);
        order.AddBudgetLine(Nexo.Domain.Inventory.OrderMaterial.BudgetLine(order.CompanyId, order.Id, true, "Trabajo", 1, 10));
        Assert.True(order.SendQuote(0, "", Now.AddHours(1)).IsSuccess);
        Assert.NotEqual(token, order.QuoteToken);
        var history = order.Versions();
        Assert.Equal("Aprobado", history[0].State);
        Assert.Equal(1.67m, history[0].Totals.Tax);
        Assert.Equal(9.77m, history[0].Totals.Balance);
        Assert.Equal(21.10m, history[1].Totals.Total);
        Assert.Equal("Enviado", history[1].State);
        order.DecideBoardQuote(false, Now.AddHours(2));
        Assert.Equal("Rechazado", order.Versions()[1].State);
    }

    private static ServiceOrder NewOrder() => ServiceOrder.Receive(Guid.NewGuid(), 1043, Guid.NewGuid(), null, "Laptop", "Asus", "X1504",
        "R9N0", "", "Golpe", "Se reinicia", Guid.NewGuid(), Tech, Now);

    private static readonly DeliveryRequirement[] Requirements =
    [
        DeliveryRequirement.Create(DeliveryRequirement.RepairCompletedKey, "Reparación completada", "", 1),
        DeliveryRequirement.Create("customer-consent", "Conformidad del cliente", "", 2),
    ];

    [Fact]
    public void Flow_follows_prototype_and_requires_diagnosis_and_work()
    {
        var order = NewOrder();
        Assert.Equal("ST-1043", order.Code);
        Assert.Equal("Ninguno", order.Accessories);
        Assert.True(order.Advance(ServiceOrderStatus.Repairing, Tech, Now).IsFailure);
        Assert.True(order.Advance(ServiceOrderStatus.Diagnosing, Tech, Now).IsSuccess);
        Assert.Equal("service.diagnosis_required", order.Advance(ServiceOrderStatus.PendingApproval, Tech, Now).Error!.Code);
        order.UpdateWork("Disco dañado", "", 64);
        Assert.True(order.Advance(ServiceOrderStatus.PendingApproval, Tech, Now).IsSuccess);
        Assert.True(order.Advance(ServiceOrderStatus.Repairing, Tech, Now).IsSuccess);
        Assert.Equal("service.work_required", order.Advance(ServiceOrderStatus.ReadyForDelivery, Tech, Now).Error!.Code);
        order.UpdateWork("Disco dañado", "Cambio de SSD", 64);
        Assert.True(order.Advance(ServiceOrderStatus.ReadyForDelivery, Tech, Now).IsSuccess);
        Assert.Contains(order.Checks, c => c.Key == DeliveryRequirement.RepairCompletedKey);
        Assert.Equal(5, order.StatusChanges.Count);
    }

    [Fact]
    public void Delivery_requires_all_requirements_and_receiver_then_closes_order()
    {
        var order = NewOrder();
        Assert.Equal("service.not_ready", order.Deliver(Requirements, [], "Ana", "0912345678", DeliveryPayment.Warranty, null, Tech, Now).Error!.Code);
        order.UpdateWork("d", "w", 10);
        foreach (var s in new[] { ServiceOrderStatus.Diagnosing, ServiceOrderStatus.PendingApproval, ServiceOrderStatus.Repairing, ServiceOrderStatus.ReadyForDelivery })
            order.Advance(s, Tech, Now);

        var missing = order.Deliver(Requirements, [], "Ana", "0912345678", DeliveryPayment.Warranty, null, Tech, Now);
        Assert.Equal("Falta: Conformidad del cliente.", missing.Error!.Message);
        Assert.True(order.Deliver(Requirements, ["customer-consent"], "", "", DeliveryPayment.Warranty, null, Tech, Now).IsFailure);
        Assert.True(order.Deliver(Requirements, ["customer-consent"], "Ana Ruiz", "0912345678", DeliveryPayment.Warranty, null, Tech, Now).IsSuccess);
        Assert.Equal(ServiceOrderStatus.Delivered, order.Status);
        Assert.Equal("service.closed", order.AddNote("Más", Tech, Now).Error!.Code);
    }

    [Fact]
    public void Notes_are_append_only_and_parts_accumulate()
    {
        var order = NewOrder();
        order.AddNote("Primera", Tech, Now);
        order.AddNote("Segunda", Tech, Now.AddMinutes(1));
        Assert.Equal(3, order.Notes.Count);
        var product = Guid.NewGuid();
        order.AddPart(product, 1, Tech, Now);
        order.AddPart(product, 2, Tech, Now);
        Assert.Equal(3, Assert.Single(order.Parts).Quantity);
        Assert.True(order.AddPart(product, 0, Tech, Now).IsFailure);
    }
}
