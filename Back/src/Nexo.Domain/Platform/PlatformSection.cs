namespace Nexo.Domain.Platform;

/// <summary>Un apartado de la configuración de la plataforma. El secreto se guarda cifrado y aparte de los demás valores.</summary>
public sealed class PlatformSection
{
    private PlatformSection() { }

    public string Section { get; private set; } = "";
    public string Data { get; private set; } = "{}";
    public string? Secret { get; private set; }
    public int Version { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string UpdatedBy { get; private set; } = "";

    public static PlatformSection Create(string section) => new() { Section = section };

    public void Change(string data, string? secret, string by, DateTimeOffset now) =>
        (Data, Secret, Version, UpdatedBy, UpdatedAt) = (data, secret, Version + 1, by, now);
}

/// <summary>Avisos y preferencias de cada superadministrador.</summary>
public sealed class PlatformUserSetting
{
    private PlatformUserSetting() { }

    public Guid UserId { get; private set; }
    public string Section { get; private set; } = "";
    public string Data { get; private set; } = "{}";
    public int Version { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static PlatformUserSetting Create(Guid user, string section) => new() { UserId = user, Section = section };

    public void Change(string data, DateTimeOffset now) => (Data, Version, UpdatedAt) = (data, Version + 1, now);
}

/// <summary>Aviso para un superadministrador. La clave evita repetir el mismo hecho; lo pendiente de enviar se reintenta.</summary>
public sealed class PlatformAlert
{
    private PlatformAlert() { }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Topic { get; private set; } = "";
    public string Key { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Detail { get; private set; } = "";
    /// <summary>Página de Nexo donde se atiende.</summary>
    public string Path { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public bool InApp { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public bool PushPending { get; private set; }
    public bool EmailPending { get; private set; }

    public static PlatformAlert Create(Guid user, string topic, string key, string title, string detail, string path, bool app, bool push, bool email, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), UserId = user, Topic = topic, Key = key, Title = Cut(title, 200), Detail = Cut(detail, 500), Path = path,
        CreatedAt = now, InApp = app, PushPending = push, EmailPending = email,
    };

    public void Pushed() => PushPending = false;
    public void Emailed() => EmailPending = false;

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";
}
