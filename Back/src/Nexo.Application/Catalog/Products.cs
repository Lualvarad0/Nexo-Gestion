using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;

namespace Nexo.Application.Catalog;

public sealed record ProductDto(
    Guid Id, string Code, string Name, string Category, string Supplier, decimal Cost, decimal CashPrice,
    decimal CardPrice, bool CardPriceIsManual, bool TracksSerial, decimal MinStock, string Source, DateTimeOffset CreatedAt)
{
    public string? Photo { get; init; }
}

public sealed record ProductListResult(PagedResult<ProductDto> Page, IReadOnlyList<string> Categories, IReadOnlyList<string> Suppliers,
    decimal CardSurchargePercent);

public sealed record ListProductsQuery(
    string? Search, string? Category, string? Supplier, string? Source, string? Sort, bool Descending, int Page = 1, int PageSize = 20);

public sealed record GetProductQuery(Guid Id);

public sealed record SaveProductCommand(
    string Code, string Name, string Category, string Supplier, decimal Cost, decimal CashPrice, decimal? CardPrice,
    bool TracksSerial, decimal MinStock)
{
    public Guid? Id { get; init; }
    public string? Photo { get; init; }
}

public sealed record DeleteProductCommand(Guid Id);

internal static class ProductMapping
{
    public static ProductDto ToDto(this Product p, decimal surcharge) => new(
        p.Id, p.Code, p.Name, p.Category, p.Supplier, p.Cost, p.CashPrice, p.EffectiveCardPrice(surcharge), p.CardPrice is not null,
        p.TracksSerial, p.MinStock, p.Source == ProductSource.Excel ? "Excel" : "Sistema", p.CreatedAt);

    public static async Task<decimal> CardSurchargeAsync(this IAppDbContext db, Guid companyId, CancellationToken ct) =>
        await db.Companies.Where(c => c.Id == companyId).Select(c => c.CardSurchargePercent).FirstOrDefaultAsync(ct);

    public static Error NotFound => Error.NotFound("product.not_found", "No encontramos el producto.");
}

internal sealed class ListProductsHandler(IAppDbContext db, ITenantContext tenant) : IHandler<ListProductsQuery, ProductListResult>
{
    public async Task<Result<ProductListResult>> Handle(ListProductsQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;

        var query = db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(term) || p.Code.ToLower().Contains(term) ||
                                     p.Supplier.ToLower().Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(q.Category)) query = query.Where(p => p.Category == q.Category);
        if (!string.IsNullOrWhiteSpace(q.Supplier)) query = query.Where(p => p.Supplier == q.Supplier);
        if (q.Source is "Excel") query = query.Where(p => p.Source == ProductSource.Excel);
        if (q.Source is "Sistema") query = query.Where(p => p.Source == ProductSource.System);

        query = (q.Sort?.ToLowerInvariant(), q.Descending) switch
        {
            ("code", false) => query.OrderBy(p => p.Code),
            ("code", true) => query.OrderByDescending(p => p.Code),
            ("category", false) => query.OrderBy(p => p.Category).ThenBy(p => p.Name),
            ("category", true) => query.OrderByDescending(p => p.Category).ThenBy(p => p.Name),
            ("supplier", false) => query.OrderBy(p => p.Supplier).ThenBy(p => p.Name),
            ("supplier", true) => query.OrderByDescending(p => p.Supplier).ThenBy(p => p.Name),
            ("cost", false) => query.OrderBy(p => p.Cost),
            ("cost", true) => query.OrderByDescending(p => p.Cost),
            ("cashprice", false) => query.OrderBy(p => p.CashPrice),
            ("cashprice", true) => query.OrderByDescending(p => p.CashPrice),
            ("createdat", false) => query.OrderBy(p => p.CreatedAt),
            ("createdat", true) => query.OrderByDescending(p => p.CreatedAt),
            (_, true) => query.OrderByDescending(p => p.Name),
            _ => query.OrderBy(p => p.Name),
        };

        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, 100);
        var total = await query.CountAsync(ct);
        var items = await query.Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var surcharge = await db.CardSurchargeAsync(companyId, ct);
        var categories = await db.Products.Select(p => p.Category).Distinct().OrderBy(c => c).ToListAsync(ct);
        var suppliers = await db.Products.Select(p => p.Supplier).Distinct().OrderBy(s => s).ToListAsync(ct);

        return new ProductListResult(
            new PagedResult<ProductDto>([.. items.Select(p => p.ToDto(surcharge))], page, size, total),
            categories, suppliers, surcharge);
    }
}

internal sealed class GetProductHandler(IAppDbContext db, ITenantContext tenant, IFileStore store) : IHandler<GetProductQuery, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(GetProductQuery q, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;
        var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == q.Id, ct);
        if (product is null) return ProductMapping.NotFound;
        return product.ToDto(await db.CardSurchargeAsync(companyId, ct)) with { Photo = await store.PhotoAsync(product.Photo, product.PhotoKey, ct) };
    }
}

internal sealed class SaveProductValidator : AbstractValidator<SaveProductCommand>
{
    public SaveProductValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage("El código es obligatorio.")
            .MaximumLength(40).WithMessage("El código admite hasta 40 caracteres.");
        RuleFor(x => x.Name).NotEmpty().WithMessage("El nombre es obligatorio.")
            .MaximumLength(160).WithMessage("El nombre admite hasta 160 caracteres.");
        RuleFor(x => x.Category).NotEmpty().WithMessage("Selecciona una categoría.").MaximumLength(80);
        RuleFor(x => x.Supplier).NotEmpty().WithMessage("Selecciona un proveedor.").MaximumLength(120);
        RuleFor(x => x.Cost).GreaterThanOrEqualTo(0).WithMessage("El costo no puede ser negativo.");
        RuleFor(x => x.CashPrice).GreaterThan(0).WithMessage("El precio de contado debe ser mayor que cero.");
        RuleFor(x => x.CardPrice).GreaterThan(0).When(x => x.CardPrice is not null)
            .WithMessage("El precio con tarjeta debe ser mayor que cero.");
        RuleFor(x => x.Photo).Must(BeJpeg).WithMessage("Adjunta una foto JPEG válida de hasta 450 KB.");
        RuleFor(x => x.MinStock).GreaterThanOrEqualTo(0).WithMessage("El stock mínimo no puede ser negativo.");
    }

    private static bool BeJpeg(string? photo)
    {
        const string prefix = "data:image/jpeg;base64,";
        if (string.IsNullOrEmpty(photo)) return true;
        if (photo.Length > prefix.Length + 600_000 || !photo.StartsWith(prefix, StringComparison.Ordinal)) return false;

        var bytes = new byte[450_000];
        return Convert.TryFromBase64Chars(photo.AsSpan(prefix.Length), bytes, out var size)
            && size >= 5 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff
            && bytes[size - 2] == 0xff && bytes[size - 1] == 0xd9;
    }
}

internal sealed class SaveProductHandler(IAppDbContext db, ITenantContext tenant, IFileStore store) : IHandler<SaveProductCommand, ProductDto>
{
    public async Task<Result<ProductDto>> Handle(SaveProductCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is not { } companyId) return Guard.NoCompany;

        var code = c.Code.Trim().ToUpperInvariant();
        if (await db.Products.AnyAsync(p => p.Code == code && p.Id != c.Id, ct))
            return Error.Conflict("product.code_taken", $"Ya existe un producto con el código {code}.");

        Product product;
        if (c.Id is { } id)
        {
            var existing = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (existing is null) return ProductMapping.NotFound;
            product = existing;
            product.Update(c.Code, c.Name, c.Category, c.Supplier, c.Cost, c.CashPrice, c.CardPrice, c.TracksSerial, c.MinStock);
        }
        else
        {
            product = Product.Create(c.Code, c.Name, c.Category, c.Supplier, c.Cost, c.CashPrice, c.CardPrice, c.TracksSerial, c.MinStock);
            db.Products.Add(product);
        }

        var replaced = c.Photo is null ? null : product.PhotoKey;
        if (c.Photo is not null) product.SetPhoto(c.Photo.Length == 0 ? null : c.Photo);
        await db.SaveChangesAsync(ct);
        await store.DeleteAsync(replaced);
        return product.ToDto(await db.CardSurchargeAsync(companyId, ct)) with { Photo = await store.PhotoAsync(product.Photo, product.PhotoKey, ct) };
    }
}

internal sealed class DeleteProductHandler(IAppDbContext db, ITenantContext tenant) : IHandler<DeleteProductCommand, Done>
{
    public async Task<Result<Done>> Handle(DeleteProductCommand c, CancellationToken ct)
    {
        if (tenant.CompanyId is null) return Guard.NoCompany;
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == c.Id, ct);
        if (product is null) return ProductMapping.NotFound;
        db.Products.Remove(product); // El interceptor lo convierte en borrado lógico.
        await db.SaveChangesAsync(ct);
        return new Done();
    }
}
