namespace Nexo.Domain.Identity;

/// <summary>Disposición de un tablero guardada por cada usuario: orden, bloques ocultos y anchos.</summary>
public sealed class UserDashboardLayout
{
    private UserDashboardLayout() { }

    public Guid UserId { get; private set; }
    /// <summary>Tablero al que pertenece. «auditoria» o «plataforma».</summary>
    public string Panel { get; private set; } = "";
    public string Layout { get; private set; } = "{}";
    public DateTimeOffset UpdatedAt { get; private set; }

    public static UserDashboardLayout Create(Guid userId, string panel, string layout, DateTimeOffset now) =>
        new() { UserId = userId, Panel = panel, Layout = layout, UpdatedAt = now };

    public void Change(string layout, DateTimeOffset now) => (Layout, UpdatedAt) = (layout, now);
}
