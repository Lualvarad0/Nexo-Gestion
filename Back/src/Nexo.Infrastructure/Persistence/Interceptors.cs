using Nexo.Domain.Service;
using System.Data.Common;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Nexo.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexo.Application.Common;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Infrastructure.Persistence;

/// <summary>
/// En cada conexión abierta fija <c>app.company_id</c>, que usan las políticas RLS de PostgreSQL. Sin empresa activa se fija
/// vacío y las políticas no devuelven filas.
/// </summary>
internal sealed class TenantConnectionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand CreateCommand(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = "select set_config('app.company_id', @company_id, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "company_id";
        parameter.Value = tenant.CompanyId?.ToString() ?? "";
        command.Parameters.Add(parameter);
        return command;
    }
}

/// <summary>
/// Antes de guardar: asigna la empresa a lo nuevo, completa la auditoría (creado/modificado por), convierte los borrados en
/// borrados lógicos y registra en <c>audit_logs</c> cada cambio de datos de la empresa.
/// </summary>
internal sealed class AuditSaveChangesInterceptor(ITenantContext tenant, ICurrentUser user, TimeProvider clock, IHttpContextAccessor http) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Apply(DbContext? context)
    {
        if (context is not NexoDbContext db) return;
        var now = clock.GetUtcNow();
        var userId = user.UserId;
        var auditEntries = new List<AuditLog>();

        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            if (entry.Entity is TenantEntity tenantEntity && entry.State == EntityState.Added)
            {
                if (tenantEntity.CompanyId == Guid.Empty)
                    tenantEntity.AssignCompany(tenant.CompanyId ?? throw new InvalidOperationException(
                        $"No hay empresa activa para guardar {entry.Entity.GetType().Name}."));
            }

            if (!db.BypassTenant && entry.Entity is ITenantEntity owned && entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && owned.CompanyId != tenant.CompanyId)
                throw new InvalidOperationException("No se pueden modificar datos de otra empresa.");

            if (!db.BypassTenant && entry.Entity is ServiceOrder created && entry.State == EntityState.Added)
            {
                created.EnableTracking();
                db.OrderNotices.Add(OrderNotice.Schedule(created, "Recibido", now));
            }
            if (!db.BypassTenant && entry.State == EntityState.Modified && entry.Entity is ServiceOrder order && order.CancellationReason == null)
            {
                order.EnableTracking();
                if (entry.Property(nameof(order.QuoteHistoryJson)).IsModified && order.QuoteState == "Enviado")
                {
                    db.OrderNotices.Add(OrderNotice.Schedule(order, "Presupuesto", now));
                }
                if (entry.Property(nameof(order.Status)).IsModified)
                {
                    if (order.Status == ServiceOrderStatus.ReadyForDelivery)
                        db.OrderNotices.Add(OrderNotice.Schedule(order, "Listo", now));
                    if (order.Status == ServiceOrderStatus.Delivered)
                        db.OrderNotices.Add(OrderNotice.Schedule(order, "Entrega", now));
                }
            }

            if (entry.Entity is not AuditableEntity auditable) continue;
            switch (entry.State)
            {
                case EntityState.Added:
                    // Los datos de ejemplo traen su fecha histórica; todo lo demás toma la fecha actual.
                    if (auditable.CreatedAt == default) auditable.MarkCreated(now, userId);
                    break;
                case EntityState.Modified:
                    auditable.MarkUpdated(now, userId);
                    break;
                case EntityState.Deleted:
                    entry.State = EntityState.Modified;
                    auditable.MarkDeleted(now, userId);
                    break;
                default:
                    continue;
            }

            if (!db.BypassTenant && entry.Entity is TenantEntity changed)
                auditEntries.Add(DataChange(entry, changed, now, userId));
            // La ficha de la empresa no es una entidad de inquilino: lo que cambia su propietario se registra aquí.
            if (!db.BypassTenant && entry.Entity is Company company && CompanySettingsAudit.Changes(entry) is { Count: > 0 } changes)
                auditEntries.Add(CompanySettingsAudit.Entry(company, changes, now, userId, user.Name));
        }

        db.AuditLogs.AddRange(auditEntries);
        var request = http.HttpContext;
        foreach (var entry in db.ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added))
            entry.Entity.SetOrigin(request?.Connection.RemoteIpAddress?.ToString(),
                request is null ? null : DeviceName.Detailed(request.Request.Headers.UserAgent.ToString()),
                automatic: request is null && entry.Entity.UserId is null);
    }

    private AuditLog DataChange(EntityEntry entry, TenantEntity entity, DateTimeOffset now, Guid? userId)
    {
        var type = entity.GetType().Name;
        var (action, verb) = entity.IsDeleted ? ("deleted", "Eliminó") : entry.State == EntityState.Added ? ("created", "Creó") : ("updated", "Editó");
        string? changes = null;
        if (action == "updated")
        {
            var modified = entry.Properties.Where(p => p.IsModified && p.Metadata.Name is not (nameof(AuditableEntity.UpdatedAt) or nameof(AuditableEntity.UpdatedBy)))
                .Select(p => p.Metadata.Name).ToArray();
            changes = JsonSerializer.Serialize(new { fields = modified });
        }
        return AuditLog.Create(AuditScope.Company, AuditCategory.DataChange, entity.CompanyId, now, userId, user.Name,
            $"{type}.{action}", $"{verb} {type} {entity.Id}", type, entity.Id.ToString(), changes);
    }
}
