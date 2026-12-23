namespace Nexo.Domain.Platform;

public sealed record Pricing(decimal Rate = 15m, bool Included = false, string Rounding = "Centavos")
{
    public static readonly Pricing Default = new();
    public (decimal Subtotal, decimal Tax, decimal Total) Calculate(decimal amount)
    {
        var basis = Included ? amount / (1 + Rate / 100m) : amount;
        var gross = Included ? amount : amount * (1 + Rate / 100m);
        var total = Math.Round(gross, Rounding == "Unidad" ? 0 : 2, MidpointRounding.AwayFromZero);
        var subtotal = Math.Round(Rounding == "Unidad" ? total / (1 + Rate / 100m) : basis, 2, MidpointRounding.AwayFromZero);
        return (subtotal, total - subtotal, total);
    }
}

public sealed record SalesRules(bool Included, string Rounding, string[] Lists);

