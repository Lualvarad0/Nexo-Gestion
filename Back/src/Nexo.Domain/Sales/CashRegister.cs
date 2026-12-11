using System.Text.Json;
using Nexo.Domain.Common;

namespace Nexo.Domain.Sales;

public sealed record CashRegisterExpense(decimal Amount, string Reason, DateTimeOffset At, Guid UserId);

public sealed class CashRegister : TenantEntity
{
    private CashRegister() { }

    public Guid BranchId { get; private set; }
    public Guid OpenedBy { get; private set; }
    public DateTimeOffset OpenedAt { get; private set; }
    public decimal OpeningCash { get; private set; }
    public Guid? ClosedBy { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public decimal? CountedCash { get; private set; }
    public decimal? ExpectedCash { get; private set; }
    public string ExpensesJson { get; private set; } = "[]";
    public uint RowVersion { get; private set; }

    public static CashRegister Open(Guid company, Guid branch, Guid cashier, DateTimeOffset now, decimal openingCash)
    {
        var register = new CashRegister { BranchId = branch, OpenedBy = cashier, OpenedAt = now, OpeningCash = openingCash };
        register.AssignCompany(company);
        return register;
    }

    public IReadOnlyList<CashRegisterExpense> Expenses() =>
        JsonSerializer.Deserialize<List<CashRegisterExpense>>(ExpensesJson) ?? [];

    public void RecordExpense(decimal amount, string reason, DateTimeOffset now, Guid user) =>
        ExpensesJson = JsonSerializer.Serialize(Expenses().Append(new CashRegisterExpense(amount, reason, now, user)));

    public void Close(decimal countedCash, decimal expectedCash, DateTimeOffset now, Guid user)
    {
        CountedCash = countedCash;
        ExpectedCash = expectedCash;
        ClosedAt = now;
        ClosedBy = user;
    }
}
