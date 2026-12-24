using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

/// <summary>Elimina espacios reservados para pruebas automáticas que pasaron el plazo de «Copias y retención» (24 horas por defecto).</summary>
public sealed class PurgeExpiredTestCompaniesJob(
    ISystemDbContext systemDb,
    TimeProvider clock,
    Nexo.Application.Platform.IPlatformSettings settings,
    IFileStore store,
    ILogger<PurgeExpiredTestCompaniesJob> logger)
{
    public const string Id = "platform-purge-expired-test-companies";
    private readonly NexoDbContext _db = (NexoDbContext)systemDb;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().AddDays(-settings.Read<Nexo.Application.Platform.RetentionSettings>().TestSpaceDays);
        var candidates = await _db.Companies.IgnoreQueryFilters().AsNoTracking()
            .Where(company => company.IsTest && company.CreatedAt <= cutoff)
            .Select(company => new { company.Id, company.Name, company.Slug, company.CreatedAt })
            .ToListAsync(cancellationToken);
        if (candidates.Count == 0) return;

        var deleteOrder = CompanyDataDeleteOrder(_db);
        var sql = _db.Database.GetService<ISqlGenerationHelper>();
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var company in candidates)
        {
            // La auditoría no se toca: es inalterable y no tiene una FK hacia la empresa que se eliminará.
            foreach (var table in deleteOrder)
            {
                var qualified = sql.DelimitIdentifier(table.Name, table.Schema);
                var sqlText = $"DELETE FROM {qualified} WHERE {sql.DelimitIdentifier(table.CompanyColumn)} = {{0}}";
                await _db.Database.ExecuteSqlRawAsync(sqlText, [company.Id], cancellationToken);
            }

            var removed = await _db.Companies.IgnoreQueryFilters()
                .Where(row => row.Id == company.Id).ExecuteDeleteAsync(cancellationToken);
            if (removed != 1)
                throw new InvalidOperationException($"No se pudo eliminar el espacio de prueba {company.Slug}.");

            _db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.System, null,
                clock.GetUtcNow(), null, "Sistema", "company.test_space.purged",
                $"Eliminó automáticamente el espacio de prueba {company.Name} ({company.Slug}), creado el {company.CreatedAt:O}.",
                "Company", company.Id.ToString(), detail: new AuditDetail { Object = company.Name, Automatic = true }));
            logger.LogInformation("Se eliminó el espacio de prueba vencido {CompanySlug} ({CompanyId}).", company.Slug, company.Id);
        }

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        foreach (var company in candidates) await store.DeleteCompanyAsync(company.Id);
    }

    private static IReadOnlyList<TenantTable> CompanyDataDeleteOrder(NexoDbContext db)
    {
        var entityTypes = db.Model.GetEntityTypes()
            .Where(entity => entity.ClrType != typeof(AuditLog) && entity.FindProperty("CompanyId") is not null)
            .Where(entity => entity.GetTableName() is not null)
            .ToArray();
        var nodes = entityTypes
            .Select(entity =>
            {
                var name = entity.GetTableName()!;
                var schema = entity.GetSchema();
                var store = StoreObjectIdentifier.Table(name, schema);
                return new TenantTable(name, schema, entity.FindProperty("CompanyId")!.GetColumnName(store) ?? "company_id");
            })
            .DistinctBy(table => (table.Schema, table.Name))
            .ToArray();
        var byEntity = entityTypes.ToDictionary(entity => entity, entity =>
        {
            var name = entity.GetTableName()!;
            return nodes.Single(table => table.Name == name && table.Schema == entity.GetSchema());
        });
        var outgoing = nodes.ToDictionary(table => table, _ => new HashSet<TenantTable>());
        var incoming = nodes.ToDictionary(table => table, _ => 0);

        foreach (var entity in entityTypes)
        foreach (var foreignKey in entity.GetForeignKeys())
        {
            if (!byEntity.TryGetValue(entity, out var dependent) ||
                !byEntity.TryGetValue(foreignKey.PrincipalEntityType, out var principal) || dependent == principal)
                continue;
            if (outgoing[dependent].Add(principal)) incoming[principal]++;
        }

        var ready = new Queue<TenantTable>(nodes.Where(node => incoming[node] == 0));
        var ordered = new List<TenantTable>(nodes.Length);
        while (ready.TryDequeue(out var current))
        {
            ordered.Add(current);
            foreach (var principal in outgoing[current])
                if (--incoming[principal] == 0) ready.Enqueue(principal);
        }

        if (ordered.Count != nodes.Length)
            throw new InvalidOperationException("No se pudo ordenar el borrado seguro de tablas por empresa; se canceló el purgado.");
        return ordered;
    }

    private sealed record TenantTable(string Name, string? Schema, string CompanyColumn);
}
