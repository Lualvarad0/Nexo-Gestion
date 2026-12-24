using System.Text.Json;

namespace Nexo.Domain.Identity;

/// <summary>Por dónde llega un tipo de aviso, además de la campana de Nexo.</summary>
public sealed record AlertTopic(bool Push, bool Email);

public static class AlertTopics
{
    public const string LateOrders = "lateOrders";
    public const string Decisions = "decisions";
    public const string LowStock = "lowStock";
    public const string Digest = "digest";
    public const string Billing = "billing";

    public static readonly IReadOnlyList<string> All = [LateOrders, Decisions, LowStock, Digest, Billing];

    /// <summary>Lo que se propone a quien activa su cuenta.</summary>
    public static readonly IReadOnlyDictionary<string, AlertTopic> Suggested = new Dictionary<string, AlertTopic>
    {
        [LateOrders] = new(true, true), [Decisions] = new(true, false), [LowStock] = new(false, true),
        [Digest] = new(false, true), [Billing] = new(false, true),
    };

    /// <summary>Tipos que solo tienen contenido para quien dirige la empresa.</summary>
    public static bool Visible(string topic, CompanyRole role) =>
        topic is LateOrders or Digest || role is CompanyRole.CompanyOwner or CompanyRole.CompanyAdmin;
}

/// <summary>Canales y tipos de aviso que eligió una persona. Sin fila, los avisos siguen como antes de que existiera esta tabla.</summary>
public sealed class UserAlertPreferences
{
    public static readonly TimeSpan ConfirmationTtl = TimeSpan.FromHours(48);
    private static readonly TimeSpan ResendWait = TimeSpan.FromMinutes(1);

    private UserAlertPreferences() { }

    public Guid UserId { get; private set; }
    public bool Push { get; private set; }
    public bool Email { get; private set; }
    public bool WhatsApp { get; private set; }
    public string Topics { get; private set; } = "{}";

    /// <summary>Correo confirmado para los avisos. Null: el de acceso.</summary>
    public string? AlertEmail { get; private set; }
    public string? PendingEmail { get; private set; }
    public string? PendingEmailHash { get; private set; }
    public DateTimeOffset? PendingEmailAt { get; private set; }

    /// <summary>Avisos ya enviados por empresa, para no repetirlos en cada revisión.</summary>
    public string Sent { get; private set; } = "{}";
    public DateTimeOffset UpdatedAt { get; private set; }

    public static UserAlertPreferences Create(Guid userId) => new() { UserId = userId };

    public void Change(bool push, bool email, bool whatsApp, IReadOnlyDictionary<string, AlertTopic> topics, DateTimeOffset now)
    {
        (Push, Email, WhatsApp, UpdatedAt) = (push, email, whatsApp, now);
        Topics = JsonSerializer.Serialize(AlertTopics.All.ToDictionary(key => key, key => Locked(key, topics.GetValueOrDefault(key) ?? AlertTopics.Suggested[key])));
    }

    public void SetPush(bool push, DateTimeOffset now) => (Push, UpdatedAt) = (push, now);

    public IReadOnlyDictionary<string, AlertTopic> ReadTopics()
    {
        var saved = JsonSerializer.Deserialize<Dictionary<string, AlertTopic>>(Topics) ?? [];
        return AlertTopics.All.ToDictionary(key => key, key => Locked(key, saved.GetValueOrDefault(key) ?? AlertTopics.Suggested[key]));
    }

    /// <summary>El plan y los pagos siempre llegan por correo.</summary>
    private static AlertTopic Locked(string key, AlertTopic topic) => key == AlertTopics.Billing ? topic with { Email = true } : topic;

    public void UseLoginEmail()
    {
        AlertEmail = null;
        ClearPending();
    }

    public void ClearPending() => (PendingEmail, PendingEmailHash, PendingEmailAt) = (null, null, null);

    public bool CanRequestEmail(DateTimeOffset now) => PendingEmailAt is not { } at || now - at >= ResendWait;

    public void RequestEmail(string email, string hash, DateTimeOffset now) => (PendingEmail, PendingEmailHash, PendingEmailAt) = (email, hash, now);

    public bool ConfirmEmail(DateTimeOffset now)
    {
        if (PendingEmail is null || PendingEmailAt is not { } at || now - at > ConfirmationTtl) return false;
        AlertEmail = PendingEmail;
        ClearPending();
        return true;
    }

    public IReadOnlyList<string> SentTo(Guid company) => ReadSent().GetValueOrDefault(company) ?? [];

    public void MarkSent(Guid company, IEnumerable<string> keys)
    {
        var sent = ReadSent();
        sent[company] = [.. keys];
        Sent = JsonSerializer.Serialize(sent);
    }

    private Dictionary<Guid, string[]> ReadSent() => JsonSerializer.Deserialize<Dictionary<Guid, string[]>>(Sent) ?? [];
}
