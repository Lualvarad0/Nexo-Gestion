using Nexo.Domain.Customers;

namespace Nexo.Domain.Tests;

public sealed class CustomerProfileTests
{
    [Fact]
    public void Display_label_does_not_count_as_invoice_name()
    {
        var c = Customer.Create("", "0912345675", PersonType.Natural, null, "Matriz", "0991234567", "qa@example.test", null);
        c.AssignCompany(Guid.NewGuid());
        c.EnsureDisplayName();
        Assert.True(c.MissingInvoiceName);
        Assert.True(c.Incomplete);
        Assert.Contains("0912345675", c.Name);
        c.CompleteInvoice("Andrea Torres", c.IdNumber, IdentificationType.Cedula, c.Mobile!, c.Email!, c.Address!);
        Assert.Equal("Andrea Torres", c.Name);
        Assert.False(c.Incomplete);
        Assert.True(Assert.Single(c.SiteAddresses).Primary);
    }

    [Fact]
    public void Existing_person_keeps_contact_and_records_consent_separately()
    {
        var c = Customer.Create("Andrea María Luna Castro", "0912345675", PersonType.Natural, "Guayaquil", "Centro",
            "099 234 5678", "cliente@example.test", null);
        Assert.Equal("Andrea María", c.FirstNames);
        Assert.Equal("Luna Castro", c.LastNames);
        Assert.Equal("+593992345678", c.Mobile);
        Assert.False(c.Incomplete);
        Assert.False(c.AcceptsWhatsApp);
        Assert.Throws<InvalidOperationException>(() => c.AddContact("Ana", CustomerContactRole.Pagos, null, null));
        var actor = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        c.SetPreferences(true, true, actor, now);
        c.SetPreferences(true, false, Guid.NewGuid(), now.AddDays(1));
        Assert.Equal(actor, c.WhatsAppConsentBy);
        Assert.Equal(now, c.WhatsAppConsentAt);
    }

    [Fact]
    public void Company_keeps_landline_and_branch_and_requires_mobile_for_billing()
    {
        var c = Customer.Create("Prueba", "0992345675001", PersonType.Legal, "Quito", "Matriz", "02 500 0000", "c@example.test", null);
        c.AssignCompany(Guid.NewGuid());
        Assert.Equal("Prueba", c.LegalName);
        Assert.Equal("02 500 0000", c.Landline);
        Assert.True(c.Incomplete);
        var person = c.AddContact("Ana", CustomerContactRole.Pagos, "0992345678", null);
        Assert.Equal(c.CompanyId, person.CompanyId);
        Assert.Equal("+593992345678", person.Mobile);
        var branch = c.AddSiteAddress("Norte", "Calle B", null, -2, -79, person.Name, person.Mobile, false, "Guayaquil");
        Assert.Equal("Guayaquil", branch.City);
        Assert.False(branch.Primary);
    }
}
