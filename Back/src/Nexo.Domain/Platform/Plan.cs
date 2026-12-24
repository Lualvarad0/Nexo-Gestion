using System.Text.RegularExpressions;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;

namespace Nexo.Domain.Platform;

/// <summary>Lo que un plan puede incluir, en el orden en que se muestra.</summary>
public enum PlanModule { Sales, Service, Inventory, Tools, Visits, WhatsApp, Reminders, BranchPermissions, FullExport }

/// <summary>Claves de los planes de fábrica. Los que se crean después llevan una clave propia.</summary>
public static class PlanKeys
{
    public const string Basic = "Basic";
    public const string Professional = "Professional";
    public const string Enterprise = "Enterprise";
}

/// <summary>Lo que se puede editar de un plan. Un límite nulo significa «sin límite».</summary>
public sealed record PlanContent(string Name, string Tagline, string Color, decimal MonthlyPrice, decimal YearlyPrice, int? MaxUsers, int? MaxBranches,
    int? StorageGb, int? OrdersPerMonth, int SupportHours, IReadOnlyList<PlanModule> Modules);

/// <summary>Plan que se vende a las empresas. Los precios son en dólares y sin IVA: son la única fuente de tarifas de Nexo.</summary>
public sealed partial class Plan
{
    private Plan() { }

    public string Key { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Tagline { get; private set; } = "";
    public string Color { get; private set; } = "";
    public int Position { get; private set; }
    public decimal MonthlyPrice { get; private set; }
    public decimal YearlyPrice { get; private set; }
    public int? MaxUsers { get; private set; }
    public int? MaxBranches { get; private set; }
    /// <summary>Espacio para fotos y PDF, en GB.</summary>
    public int? StorageGb { get; private set; }
    public int? OrdersPerMonth { get; private set; }
    public int SupportHours { get; private set; }
    public string[] Modules { get; private set; } = [];

    /// <summary>Precio ya anunciado a las empresas que todavía no rige.</summary>
    public decimal? NextMonthlyPrice { get; private set; }
    public decimal? NextYearlyPrice { get; private set; }
    public DateTimeOffset? NextPriceAt { get; private set; }

    public const int PriceNoticeDays = 30;

    public static Result<Plan> Create(string key, int position, PlanContent content)
    {
        var plan = new Plan { Key = key, Position = position, MonthlyPrice = content.MonthlyPrice, YearlyPrice = content.YearlyPrice };
        var result = plan.Update(content);
        return result.IsFailure ? result.Error! : plan;
    }

    /// <summary>Cambia todo menos el precio, que tiene su propia regla de aviso.</summary>
    public Result Update(PlanContent c)
    {
        if (string.IsNullOrWhiteSpace(c.Name) || c.Name.Trim().Length > 40) return Error.Validation("plan.name", "Escribe un nombre de hasta 40 letras.");
        if (string.IsNullOrWhiteSpace(c.Tagline) || c.Tagline.Trim().Length > 80) return Error.Validation("plan.tagline", "Escribe una frase corta de hasta 80 letras.");
        if (!ColorPattern().IsMatch(c.Color)) return Error.Validation("plan.color", "Elige un color válido.");
        if (!ValidPrice(c.MonthlyPrice) || !ValidPrice(c.YearlyPrice)) return Error.Validation("plan.price", "El precio debe estar entre 0 y 99 999, con hasta dos decimales.");
        if (c.MaxUsers is < 1 or > 100_000 || c.MaxBranches is < 1 or > 10_000 || c.StorageGb is < 1 or > 100_000 || c.OrdersPerMonth is < 1 or > 10_000_000)
            return Error.Validation("plan.limits", "Cada límite debe ser mayor que cero. Déjalo vacío si no hay límite.");
        if (c.SupportHours is < 1 or > 720) return Error.Validation("plan.support", "El tiempo de respuesta debe estar entre 1 y 720 horas.");
        if (c.Modules.Count == 0 || c.Modules.Any(m => !Enum.IsDefined(m))) return Error.Validation("plan.modules", "Elige al menos un módulo.");
        (Name, Tagline, Color) = (c.Name.Trim(), c.Tagline.Trim(), c.Color.ToLowerInvariant());
        (MaxUsers, MaxBranches, StorageGb, OrdersPerMonth, SupportHours) = (c.MaxUsers, c.MaxBranches, c.StorageGb, c.OrdersPerMonth, c.SupportHours);
        Modules = [.. c.Modules.Distinct().Order().Select(m => m.ToString())];
        return Result.Success();
    }

    public void SetPrice(decimal monthly, decimal yearly)
    {
        (MonthlyPrice, YearlyPrice) = (monthly, yearly);
        (NextMonthlyPrice, NextYearlyPrice, NextPriceAt) = (null, null, null);
    }

    public void AnnouncePrice(decimal monthly, decimal yearly, DateTimeOffset from) =>
        (NextMonthlyPrice, NextYearlyPrice, NextPriceAt) = (monthly, yearly, from);

    /// <summary>Pone a regir el precio anunciado cuando llega su fecha.</summary>
    public bool ApplyAnnouncedPrice(DateTimeOffset now)
    {
        if (NextPriceAt is not { } at || at > now) return false;
        SetPrice(NextMonthlyPrice ?? MonthlyPrice, NextYearlyPrice ?? YearlyPrice);
        return true;
    }

    public bool Includes(PlanModule module) => Modules.Contains(module.ToString());

    /// <summary>Si el plan da acceso a un módulo de la aplicación. Inicio, calendario, equipo, configuración y reportes vienen en todos.</summary>
    public bool Includes(Module module) => module switch
    {
        Module.Customers or Module.Sales or Module.CustomerOrders => Includes(PlanModule.Sales),
        Module.Service => Includes(PlanModule.Service),
        Module.Inventory or Module.Purchases => Includes(PlanModule.Inventory),
        Module.Tools => Includes(PlanModule.Tools),
        Module.Visits => Includes(PlanModule.Visits),
        _ => true,
    };

    public static string Label(PlanModule module) => module switch
    {
        PlanModule.Sales => "Clientes y ventas",
        PlanModule.Service => "Servicio técnico y órdenes",
        PlanModule.Inventory => "Inventario y bodegas",
        PlanModule.Tools => "Herramientas y kits",
        PlanModule.Visits => "Visitas en sitio",
        PlanModule.WhatsApp => "WhatsApp automático",
        PlanModule.Reminders => "Recordatorios y resumen",
        PlanModule.BranchPermissions => "Permisos por sucursal",
        _ => "Exportación completa",
    };

    /// <summary>Los tres planes con los que arranca Nexo.</summary>
    public static IReadOnlyList<(string Key, PlanContent Content)> Defaults { get; } =
    [
        (PlanKeys.Basic, new("Básico", "Para empezar a ordenarse", "#257de0", 19, 190, 4, 1, 5, null, 24,
            [PlanModule.Sales, PlanModule.Service, PlanModule.Inventory, PlanModule.Reminders])), // La maqueta no traía Inventario, pero vender necesita stock.
        (PlanKeys.Professional, new("Profesional", "Equipos que crecen", "#7c3aed", 39, 390, 12, 3, 20, null, 8,
            [PlanModule.Sales, PlanModule.Service, PlanModule.Inventory, PlanModule.Tools, PlanModule.Visits, PlanModule.WhatsApp, PlanModule.Reminders])),
        (PlanKeys.Enterprise, new("Empresarial", "Varias sucursales", "#00b894", 89, 890, null, null, 100, null, 4, Enum.GetValues<PlanModule>())),
    ];

    private static bool ValidPrice(decimal price) => price is >= 0 and <= 99_999 && decimal.Round(price, 2) == price;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();
}
