using Nexo.Domain.Common;

namespace Nexo.Domain.Platform;

/// <summary>Ajustes de toda la plataforma. Hay una sola fila.</summary>
public sealed class PlatformSettings
{
    public const int SingleId = 1;

    private PlatformSettings() { }

    public int Id { get; private set; } = SingleId;
    /// <summary>Mientras esté apagado nadie puede quedar en «Pagado» y no se genera ningún cobro.</summary>
    public bool BillingActive { get; private set; }
    public DateTimeOffset? BillingChangedAt { get; private set; }
    /// <summary>Usuarios por encima del límite que se permiten durante la gracia. Cero: sin gracia.</summary>
    public int GraceUsers { get; private set; } = 2;
    public int GraceDays { get; private set; } = 15;

    public Result SetBilling(bool active, DateTimeOffset now)
    {
        if (BillingActive == active) return Error.Conflict("billing.unchanged", active ? "Los cobros ya están activos." : "Los cobros ya están desactivados.");
        (BillingActive, BillingChangedAt) = (active, now);
        return Result.Success();
    }

    public Result SetGrace(int users, int days)
    {
        if (users is < 0 or > 100) return Error.Validation("grace.users", "Los usuarios extra deben estar entre 0 y 100.");
        if (days is < 1 or > 90) return Error.Validation("grace.days", "La gracia debe durar entre 1 y 90 días.");
        (GraceUsers, GraceDays) = (users, days);
        return Result.Success();
    }
}
