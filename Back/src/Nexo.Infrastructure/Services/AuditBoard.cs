using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Identity;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Services;

/// <summary>Lecturas del tablero de auditoría. Solo ve acciones de plataforma y de seguridad: los datos operativos de cada empresa no salen aquí.</summary>
internal sealed class AuditBoard(ISystemDbContext systemDb, ICurrentUser user, TimeProvider clock) : IAuditBoard
{
    private const int PageSize = 50;
    private const int ExportLimit = 50_000;
    private static readonly TimeSpan Ecuador = TimeSpan.FromHours(-5);
    private readonly NexoDbContext _db = (NexoDbContext)systemDb;

    private static readonly Dictionary<string, AuditCategory[]> Categories = new()
    {
        ["altas"] = [AuditCategory.Administrative],
        ["soporte"] = [AuditCategory.SupportAccess],
        ["suspensiones"] = [AuditCategory.Suspension, AuditCategory.Reactivation],
        ["datos"] = [AuditCategory.DataChange],
        ["seguridad"] = [AuditCategory.Security],
        ["sistema"] = [AuditCategory.System],
    };

    private static readonly Dictionary<AuditCategory, string> Slugs =
        Categories.SelectMany(c => c.Value.Select(v => (v, c.Key))).ToDictionary(x => x.v, x => x.Key);

    private static readonly Dictionary<string, string> CategoryNames = new()
    {
        ["altas"] = "Altas e invitaciones", ["soporte"] = "Accesos de soporte", ["suspensiones"] = "Suspensiones y reactivaciones",
        ["datos"] = "Cambios de datos", ["seguridad"] = "Seguridad y roles", ["sistema"] = "Sistema",
    };

    private static readonly Expression<Func<AuditLog, bool>> IsVisible = a => a.Scope == AuditScope.Platform || a.Category == AuditCategory.Security;

    /// <summary>De cada grupo de intentos fallidos solo queda el último.</summary>
    private IQueryable<AuditLog> Records => _db.AuditLogs.AsNoTracking().Where(IsVisible)
        .Where(a => a.GroupId == null || !_db.AuditLogs.Any(b => b.GroupId == a.GroupId && b.OccurredAt > a.OccurredAt));

    private static DateTimeOffset StartOf(DateOnly day) => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), Ecuador).ToUniversalTime();

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Ecuador).DateTime);

    public async Task<Result<AuditPage>> ListAsync(AuditFilter filter, string? cursor, CancellationToken ct)
    {
        if (filter.Category is { Length: > 0 } slug && !Categories.ContainsKey(slug))
            return Error.Validation("auditoria.categoria", "Selecciona una categoría válida.");
        var common = Common(filter);
        var query = Narrow(common, filter);
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!TryReadCursor(cursor, out var at, out var id)) return Error.Validation("auditoria.cursor", "Vuelve a cargar el historial.");
            query = query.Where(a => EF.Functions.LessThan(ValueTuple.Create(a.OccurredAt, a.Id), ValueTuple.Create(at, id)));
        }
        var rows = await query.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id).Take(PageSize + 1).ToListAsync(ct);
        var next = rows.Count > PageSize ? WriteCursor(rows[PageSize - 1]) : null;
        var items = await DescribeAsync([.. rows.Take(PageSize)], ct);

        IReadOnlyDictionary<string, int>? counts = null;
        if (string.IsNullOrEmpty(cursor))
        {
            var grouped = await common.GroupBy(a => a.Category).Select(g => new { g.Key, Total = g.Count(), Sensitive = g.Count(a => a.Sensitive) }).ToListAsync(ct);
            var result = Categories.ToDictionary(c => c.Key, c => grouped.Where(g => c.Value.Contains(g.Key)).Sum(g => g.Total));
            result["todas"] = grouped.Sum(g => g.Total);
            result["sensibles"] = grouped.Sum(g => g.Sensitive);
            counts = result;
        }
        return new AuditPage(items, next, counts, rows.Count > 0 || await _db.AuditLogs.AnyAsync(IsVisible, ct));
    }

    /// <summary>Filtros que también afectan a los conteos. La categoría y «solo sensibles» no: cada etiqueta muestra cuántos habría al tocarla.</summary>
    private IQueryable<AuditLog> Common(AuditFilter filter)
    {
        var query = Records;
        if (filter.From is { } from) { var start = StartOf(from); query = query.Where(a => a.OccurredAt >= start); }
        if (filter.To is { } to) { var end = StartOf(to.AddDays(1)); query = query.Where(a => a.OccurredAt < end); }
        if (filter.CompanyId is { } company) query = query.Where(a => a.CompanyId == company);
        if (filter.HideAutomatic) query = query.Where(a => a.Automatic != true);
        if (filter.Person?.Trim() is { Length: > 0 } person)
            query = Guid.TryParse(person, out var userId) ? query.Where(a => a.UserId == userId) : query.Where(a => a.UserId == null && a.UserName == person);
        if (filter.Text?.Trim() is { Length: > 0 } text)
        {
            var like = "%" + text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
            var exact = Guid.TryParse(text, out var id) ? id : (Guid?)null;
            query = query.Where(a => (exact != null && (a.Id == exact || a.CompanyId == exact)) || EF.Functions.ILike(a.UserName, like) || EF.Functions.ILike(a.Description, like) ||
                EF.Functions.ILike(a.ObjectName!, like) || EF.Functions.ILike(a.Reason!, like) || EF.Functions.ILike(a.IpAddress!, like) ||
                _db.Companies.Any(c => c.Id == a.CompanyId && (EF.Functions.ILike(c.Name, like) || EF.Functions.ILike(c.Slug, like))));
        }
        return query;
    }

    private static IQueryable<AuditLog> Narrow(IQueryable<AuditLog> query, AuditFilter filter)
    {
        if (filter.Category is { Length: > 0 } slug)
        {
            var categories = Categories[slug];
            query = query.Where(a => categories.Contains(a.Category));
        }
        return filter.OnlySensitive ? query.Where(a => a.Sensitive) : query;
    }

    private static string WriteCursor(AuditLog a) => $"{a.OccurredAt.UtcTicks:x}-{a.Id:N}";

    private static bool TryReadCursor(string value, out DateTimeOffset at, out Guid id)
    {
        at = default; id = default;
        var parts = value.Split('-');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var ticks) ||
            ticks < 0 || ticks > DateTimeOffset.MaxValue.UtcTicks || !Guid.TryParseExact(parts[1], "N", out id)) return false;
        at = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }

    private async Task<IReadOnlyList<AuditItem>> DescribeAsync(IReadOnlyList<AuditLog> rows, CancellationToken ct)
    {
        var companyIds = rows.Where(r => r.CompanyId != null).Select(r => r.CompanyId!.Value).Distinct().ToList();
        var companies = await _db.Companies.IgnoreQueryFilters().AsNoTracking().Where(c => companyIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.LogoInitials, c.LogoBackground }).ToDictionaryAsync(c => c.Id, ct);
        var groups = rows.Where(r => r.GroupId != null).Select(r => r.GroupId).Distinct().ToList();
        var attempts = groups.Count == 0 ? [] : await _db.AuditLogs.Where(a => groups.Contains(a.GroupId)).GroupBy(a => a.GroupId!.Value)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return [.. rows.Select(a =>
        {
            var company = a.CompanyId is { } id ? companies.GetValueOrDefault(id) : null;
            var count = a.GroupId is { } group ? attempts.GetValueOrDefault(group, 1) : 1;
            var (person, verb, target) = AuditPhrases.Of(a, company?.Name, count);
            return new AuditItem(a.Id, a.OccurredAt, person, verb, target, a.Action, Slugs[a.Category], a.CompanyId, company?.Name,
                company?.LogoInitials, company?.LogoBackground, a.Reason, a.Result, a.IpAddress, a.Device, a.Sensitive, a.Automatic == true, count);
        })];
    }

    public async Task<Result<AuditItemDetail>> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await _db.AuditLogs.AsNoTracking().Where(IsVisible).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (row is null) return Error.NotFound("auditoria.no_existe", "No encontramos ese registro.");
        var item = (await DescribeAsync([row], ct))[0];
        var first = row.GroupId is { } group ? await _db.AuditLogs.Where(a => a.GroupId == group).MinAsync(a => (DateTimeOffset?)a.OccurredAt, ct) : null;
        var seal = await _db.Database.SqlQuery<SealRow>($"""
            SELECT s.seq, s.hash, s.previous_hash, s.hash = audit_fingerprint(a, s.seq, s.previous_hash) AND NOT EXISTS (
                SELECT FROM audit_seals p WHERE p.seq = s.seq - 1 AND p.hash <> s.previous_hash) AS intact
            FROM audit_seals s JOIN audit_logs a ON a.id = s.audit_id WHERE s.audit_id = {id}
            """).FirstOrDefaultAsync(ct);
        return new AuditItemDetail(item, row.Description, ReadChanges(row.Changes), item.Attempts > 1 ? first : null,
            seal is null ? null : new AuditSealInfo(seal.Seq, seal.Hash, seal.PreviousHash, seal.Intact));
    }

    private sealed record SealRow(long Seq, string Hash, string PreviousHash, bool Intact);

    private static IReadOnlyList<AuditChange> ReadChanges(string? json)
    {
        if (json is null) return [];
        try { return JsonSerializer.Deserialize<List<AuditChange>>(json, JsonSerializerOptions.Web) ?? []; }
        catch (JsonException) { return []; } // Formato antiguo: solo nombres internos de campos.
    }

    public async Task<AuditOptions> OptionsAsync(CancellationToken ct)
    {
        var people = await Records.Where(a => a.Action != "login.failed").GroupBy(a => new { a.UserId, Name = a.UserId == null ? a.UserName : "" })
            .Select(g => new { g.Key.UserId, Name = g.Max(a => a.UserName) }).Take(300).ToListAsync(ct);
        var companies = await _db.Companies.AsNoTracking().OrderBy(c => c.Name).Select(c => new AuditOption(c.Id.ToString(), c.Name)).ToListAsync(ct);
        return new AuditOptions([.. people.Select(p => new AuditOption(p.UserId?.ToString() ?? p.Name!, p.Name!)).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)], companies);
    }

    public async Task<AuditSummary> SummaryAsync(int days, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = Today;
        var (start, week) = (StartOf(today.AddDays(1 - days)), StartOf(today.AddDays(-6)));
        var since = start < week ? start : week;
        var rows = await Records.Where(a => a.OccurredAt >= since)
            .Select(a => new { a.Id, a.OccurredAt, a.UserId, a.UserName, a.Category, a.Action, a.Sensitive, a.IpAddress, a.ObjectName }).ToListAsync(ct);
        var failures = await _db.AuditLogs.AsNoTracking().Where(a => a.Action == "login.failed" && a.OccurredAt >= since)
            .Select(a => new { a.OccurredAt, a.IpAddress, a.ObjectName }).ToListAsync(ct);
        var grants = await _db.SupportGrants.AsNoTracking().Where(g => g.StartedAt >= since || (g.EndedAt == null && g.ExpiresAt > now)).ToListAsync(ct);

        DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.ToOffset(Ecuador).DateTime);
        int[] Week(IEnumerable<DateTimeOffset> moments)
        {
            var perDay = moments.GroupBy(Day).ToDictionary(g => g.Key, g => g.Count());
            return [.. Enumerable.Range(-6, 7).Select(i => perDay.GetValueOrDefault(today.AddDays(i)))];
        }

        var range = rows.Where(r => r.OccurredAt >= start).ToList();
        // «Hoy» se reparte por horas; los demás rangos, por días.
        var activity = days == 1
            ? Enumerable.Range(0, now.ToOffset(Ecuador).Hour + 1).Select(h => start.AddHours(h)).Select(from =>
            {
                var slot = range.Where(r => r.OccurredAt >= from && r.OccurredAt < from.AddHours(1)).ToList();
                return new AuditActivity(from, slot.Count(r => !r.Sensitive), slot.Count(r => r.Sensitive));
            }).ToList()
            : range.GroupBy(r => Day(r.OccurredAt)).ToDictionary(g => g.Key) is var perDay
                ? [.. Enumerable.Range(1 - days, days).Select(i => today.AddDays(i)).Select(day => new AuditActivity(StartOf(day),
                    perDay.GetValueOrDefault(day)?.Count(r => !r.Sensitive) ?? 0, perDay.GetValueOrDefault(day)?.Count(r => r.Sensitive) ?? 0))]
                : [];

        var authors = range.Where(r => r.Action != "login.failed").GroupBy(r => r.UserId?.ToString() ?? r.UserName)
            .Select(g => new { g.First().UserId, Name = g.MaxBy(r => r.OccurredAt)!.UserName, Last = g.Max(r => r.OccurredAt), Count = g.Count() })
            .OrderByDescending(g => g.Count).ToList();
        var top = authors.Take(5).ToList();
        var topIds = top.Where(a => a.UserId != null).Select(a => a.UserId!.Value).ToList();
        var admins = await _db.Users.Where(u => topIds.Contains(u.Id) && u.IsPlatformAdmin).Select(u => u.Id).ToListAsync(ct);
        var roles = (await _db.Memberships.IgnoreQueryFilters().AsNoTracking().Where(m => topIds.Contains(m.UserId))
            .Join(_db.Companies.IgnoreQueryFilters(), m => m.CompanyId, c => c.Id, (m, c) => new { m.UserId, m.Role, c.Name }).ToListAsync(ct))
            .GroupBy(m => m.UserId).ToDictionary(g => g.Key, g => $"{RoleNames.Spanish(g.First().Role)} · {g.First().Name}");

        var blocked = range.Where(r => r.Action == "login.blocked").ToList();
        var failed = failures.Where(f => f.OccurredAt >= start).ToList();
        var blockedIps = blocked.Where(b => b.IpAddress != null).Select(b => b.IpAddress!).ToHashSet();
        var devices = range.Where(r => r.Action == "device.new").OrderByDescending(r => r.OccurredAt).ToList();
        var security = new AuditSecurity(failed.Count, blockedIps.Count, devices.Count, range.Count(r => r.Action == "login.succeeded"),
            blocked.Count, [.. failed.Where(f => f.IpAddress != null).GroupBy(f => f.IpAddress!)
                .Select(g => new AuditAddress(g.Key, g.Count(), g.MaxBy(f => f.OccurredAt)!.ObjectName, blockedIps.Contains(g.Key), g.Max(f => f.OccurredAt)))
                .OrderByDescending(a => a.Blocked).ThenByDescending(a => a.Attempts).Take(3)],
            [.. devices.Take(2).Select(d => new AuditDevice(d.Id, d.UserName, d.ObjectName ?? "Dispositivo", d.OccurredAt))]);

        var inRange = grants.Where(g => g.StartedAt >= start).ToList();
        var sessions = await SessionsAsync([.. grants.Where(g => Day(g.StartedAt) == today || g.IsActive(now)).OrderBy(g => g.StartedAt)], now, ct);
        return new AuditSummary(now, days, authors.Count(a => a.UserId != null), new(range.Count, Week(rows.Select(r => r.OccurredAt))),
            new(range.Count(r => r.Sensitive), Week(rows.Where(r => r.Sensitive).Select(r => r.OccurredAt))),
            new(inRange.Count, Week(grants.Select(g => g.StartedAt))), inRange.Sum(g => Minutes(g, now)),
            new(failed.Count, Week(failures.Select(f => f.OccurredAt))), activity,
            Categories.ToDictionary(c => c.Key, c => range.Count(r => c.Value.Contains(r.Category))),
            [.. top.Select(a => new AuditPerson(a.Name, a.UserId?.ToString(), a.UserId is not { } id ? a.Name == "Sistema" ? "Tareas automáticas" : "Proceso del servidor"
                : admins.Contains(id) ? "Superadministrador" : roles.GetValueOrDefault(id, "Sin empresa activa"), a.Last, a.Count))],
            security, sessions, [.. sessions.Where(s => s.State == "abierta")], await IntegrityAsync(ct));
    }

    private static DateTimeOffset End(SupportAccessGrant g, DateTimeOffset now) => g.EndedAt is { } ended && ended < g.ExpiresAt ? ended : g.ExpiresAt < now ? g.ExpiresAt : now;

    private static int Minutes(SupportAccessGrant g, DateTimeOffset now) => (int)Math.Round((End(g, now) - g.StartedAt).TotalMinutes);

    private async Task<IReadOnlyList<AuditSupportSession>> SessionsAsync(IReadOnlyList<SupportAccessGrant> grants, DateTimeOffset now, CancellationToken ct)
    {
        var companyIds = grants.Select(g => g.CompanyId).Distinct().ToList();
        var userIds = grants.Select(g => g.PlatformUserId).Distinct().ToList();
        var companies = await _db.Companies.IgnoreQueryFilters().AsNoTracking().Where(c => companyIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var people = await _db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return [.. grants.Select(g =>
        {
            var company = companies.GetValueOrDefault(g.CompanyId);
            var open = g.IsActive(now);
            return new AuditSupportSession(g.Id, g.CompanyId, company?.Name ?? "Empresa eliminada", company?.LogoInitials, company?.LogoBackground,
                people.GetValueOrDefault(g.PlatformUserId, "Superadministrador"), AuditSecrets.Mask(g.Reason), g.Ticket, !g.AllowWrites, g.StartedAt,
                g.ExpiresAt, open ? null : End(g, now), open ? "abierta" : g.EndedAt is { } ended && ended < g.ExpiresAt ? "cerrada" : "vencida", Minutes(g, now));
        })];
    }

    public async Task<AuditIntegrityInfo> IntegrityAsync(CancellationToken ct)
    {
        var last = await _db.AuditChecks.AsNoTracking().OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);
        var week = StartOf(Today.AddDays(-6));
        var checks = await _db.AuditChecks.AsNoTracking().Where(c => c.CheckedAt >= week).Select(c => new { c.CheckedAt, c.Problem }).ToListAsync(ct);
        var broken = checks.Where(c => c.Problem != null).Select(c => DateOnly.FromDateTime(c.CheckedAt.ToOffset(Ecuador).DateTime)).ToHashSet();
        return new AuditIntegrityInfo(last?.Intact, last?.Problem, last?.CheckedAt, await _db.AuditLogs.LongCountAsync(ct),
            await _db.AuditLogs.MinAsync(a => (DateTimeOffset?)a.OccurredAt, ct),
            [.. Enumerable.Range(-6, 7).Select(i => broken.Contains(Today.AddDays(i)) ? 0 : 100)]);
    }

    public async Task<Result<byte[]>> ExportAsync(AuditFilter filter, CancellationToken ct)
    {
        if (filter.Category is { Length: > 0 } slug && !Categories.ContainsKey(slug))
            return Error.Validation("auditoria.categoria", "Selecciona una categoría válida.");
        var rows = await Narrow(Common(filter), filter).OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id).Take(ExportLimit).ToListAsync(ct);
        var csv = new StringBuilder("\uFEFF");
        void Line(IEnumerable<string?> cells) => csv.AppendJoin(';', cells.Select(Cell)).Append("\r\n");
        Line(["Fecha", "Hora", "Persona", "Acción", "Objeto", "Categoría", "Empresa", "Motivo", "Resultado", "IP", "Dispositivo", "Sensible", "Automática", "Intentos", "Cambios", "Identificador"]);
        var items = await DescribeAsync(rows, ct);
        for (var i = 0; i < rows.Count; i++)
        {
            var (item, at) = (items[i], rows[i].OccurredAt.ToOffset(Ecuador));
            Line([at.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), at.ToString("HH:mm:ss", CultureInfo.InvariantCulture), item.Person, item.Verb, item.Object,
                CategoryNames[item.Category], item.CompanyName, item.Reason, item.Result, item.Ip, item.Device, item.Sensitive ? "Sí" : "No", item.Automatic ? "Sí" : "No",
                item.Attempts.ToString(CultureInfo.InvariantCulture),
                string.Join(" | ", ReadChanges(rows[i].Changes).Select(c => $"{c.Field}: {c.Before ?? "—"} → {c.After ?? "—"}")), item.Id.ToString()]);
        }
        _db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, AuditCategory.Security, null, clock.GetUtcNow(), user.UserId, user.Name, "audit.exported",
            $"Exportó {rows.Count} registros de la auditoría.", "AuditLog", detail: new AuditDetail { Object = $"{rows.Count} registros de la auditoría" }));
        await _db.SaveChangesAsync(ct);
        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    /// <summary>Comillas dobles escapadas, y un apóstrofo si el texto podría ejecutarse como fórmula al abrirlo en Excel.</summary>
    private static string Cell(string? value)
    {
        var text = (value ?? "").ReplaceLineEndings(" ");
        if (text.Length > 0 && "=+-@\t".Contains(text[0])) text = "'" + text;
        return '"' + text.Replace("\"", "\"\"") + '"';
    }

    public async Task<Result<Done>> CloseSupportAsync(Guid grantId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var grant = await _db.SupportGrants.FirstOrDefaultAsync(g => g.Id == grantId, ct);
        if (grant is null) return Error.NotFound("support.none", "No encontramos ese acceso de soporte.");
        if (!grant.IsActive(now)) return Error.Conflict("support.ended", "El acceso de soporte ya terminó.");
        foreach (var session in await _db.Sessions.Where(s => s.SupportGrantId == grantId && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "support_closed");
        await SupportAudit.EndAsync(systemDb, grant, user.UserId ?? grant.PlatformUserId, user.Name, now, "Desde el tablero de auditoría", ct);
        await _db.SaveChangesAsync(ct);
        return new Done();
    }
}
