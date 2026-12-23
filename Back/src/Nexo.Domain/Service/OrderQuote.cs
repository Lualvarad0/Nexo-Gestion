using System.Text.Json;
using Nexo.Domain.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Inventory;

namespace Nexo.Domain.Service;

public sealed record QuoteLine(string Description, bool Labor, decimal Quantity, decimal UnitPrice, decimal Amount);
public sealed record QuoteTotals(decimal Subtotal, decimal Rate, decimal Tax, decimal Total, decimal Paid, decimal Balance, bool Included = false, string Rounding = "Centavos");
public sealed record QuoteVersion(int Number, DateTimeOffset SentAt, string State, DateTimeOffset? AnsweredAt,
    QuoteLine[] Lines, QuoteTotals Totals, string Proposal);

public sealed partial class ServiceOrder
{
    public string? QuoteHistoryJson { get; private set; }
    public void EnableTracking() => QuoteToken ??= Guid.NewGuid();

    public Guid? QuoteToken { get; private set; }

    public QuoteVersion[] Versions() => QuoteHistoryJson is null ? [] :
        JsonSerializer.Deserialize<QuoteVersion[]>(QuoteHistoryJson) ?? [];

    public Pricing QuotePolicy(Pricing fallback) => Versions().LastOrDefault()?.Totals is {} saved
        ? new(saved.Rate, saved.Included, saved.Rounding) : fallback;

    public QuoteTotals CalculateQuote(decimal rate) => CalculateQuote(new Pricing(rate));

    public QuoteTotals CalculateQuote(Pricing policy)
    {
        var (subtotal, tax, total) = policy.Calculate(QuoteState == "Rechazado" ? ReviewFee ?? 0m : Parts.Sum(p => p.TotalPrice));
        var paid = IsClosed && Payment == DeliveryPayment.PaidAtCashier ? Math.Max(AdvancePaid, total) : AdvancePaid;
        return new(subtotal, policy.Rate, tax, total, paid, Math.Max(0, total - paid), policy.Included, policy.Rounding);
    }

    public Result SendQuote(decimal rate, string proposal, DateTimeOffset now) => SendQuote(new Pricing(rate), proposal, now);

    public Result SendQuote(Pricing rate, string proposal, DateTimeOffset now)
    {
        var totals = CalculateQuote(rate);
        if (Parts.Count == 0 || totals.Total <= 0)
            return Error.Validation("service.quote_empty", "Agrega al menos una línea con importe positivo antes de solicitar aprobación.");
        var history = Versions();
        var lines = Parts.OrderBy(p => p.Id).Select(p => new QuoteLine(
            string.IsNullOrWhiteSpace(p.Description) ? "Repuesto" : p.Description,
            p.Labor, p.Quantity, p.UnitPrice, p.TotalPrice)).ToArray();
        var version = new QuoteVersion(history.Length + 1, now, "Enviado", null, lines, totals, proposal);
        QuoteHistoryJson = JsonSerializer.Serialize(history.Append(version));
        if (history.Length > 0 || QuoteToken == null) QuoteToken = Guid.NewGuid();
        SetBoardQuote(totals.Total, proposal, now);
        return Result.Success();
    }

    public void RefreshDraft(Pricing rate)
    {
        ServiceCost = CalculateQuote(rate).Total;
        MaterialsCharged = 0;
        QuoteRevision++;
    }

    public int QuoteRevision { get; private set; }

    public void AddBudgetLine(OrderMaterial line) => _parts.Add(line);
    public void RemoveBudgetLine(OrderMaterial line) => _parts.Remove(line);
}
