using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Nexo.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;
using Nexo.Infrastructure.Seeding;
using Npgsql;

namespace Nexo.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string Section = "Database";

    /// <summary>Rol sin privilegios con el que la API lee y escribe datos de empresa (sujeto a RLS). Lo crea la migración.</summary>
    public const string AppRole = "nexo_app";

    /// <summary>Contraseña del rol <c>nexo_app</c>. Se define en user-secrets o en la variable <c>Database__AppRolePassword</c>.</summary>
    public string AppRolePassword { get; set; } = "";

    public bool MigrateOnStartup { get; set; }

    /// <summary>Cadena de conexión del rol de la aplicación, derivada de la cadena propietaria.</summary>
    public static string AppConnectionString(string ownerConnectionString, string appRolePassword) =>
        new NpgsqlConnectionStringBuilder(ownerConnectionString) { Username = AppRole, Password = appRolePassword }.ConnectionString;
}

public static class DatabaseInitializer
{
    /// <summary>Aplica migraciones, habilita el inicio de sesión del rol de la aplicación y carga los datos de ejemplo si corresponde.</summary>
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        var db = (NexoDbContext)scope.ServiceProvider.GetRequiredService<ISystemDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseInitializer));

        if (options.MigrateOnStartup)
        {
            await db.Database.MigrateAsync(cancellationToken);
            await SetAppRolePasswordAsync(db, options.AppRolePassword, cancellationToken);
            logger.LogInformation("Base de datos actualizada.");
        }

        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        if (configuration.GetValue<bool>("Deployment:Public"))
        {
            if (configuration.GetValue<bool>("Seed:Enabled"))
                throw new InvalidOperationException("El perfil público no admite datos de ejemplo: desactiva Seed:Enabled.");
            await DisableDemoAccountsAsync(scope.ServiceProvider, db, logger, cancellationToken);
        }

        await BootstrapPlatformAdminAsync(scope.ServiceProvider, db, logger, cancellationToken);
        var seeder = scope.ServiceProvider.GetRequiredService<DevSeeder>();
        await seeder.SeedAsync(cancellationToken, services.GetRequiredService<IHostEnvironment>().IsDevelopment());
    }

    private const string DefaultPlatformAdminEmail = "cornestonedevelopment@gmail.com";

    /// <summary>
    /// Perfil público: las cuentas de ejemplo del seed comparten una contraseña conocida. Si la base las tiene
    /// (por ejemplo, porque antes se levantó con datos de prueba), se bloquean, pierden la contraseña y se cierran sus sesiones.
    /// </summary>
    private static async Task DisableDemoAccountsAsync(IServiceProvider services, NexoDbContext db, ILogger logger, CancellationToken ct)
    {
        var users = services.GetRequiredService<UserManager<AppUser>>();
        var marker = DevSeeder.DemoAccountsCreatedAt;
        var demo = await users.Users.Where(u => u.CreatedAt == marker && (u.PasswordHash != null || u.LockoutEnd == null)).ToListAsync(ct);
        if (demo.Count == 0) return;

        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        foreach (var user in demo)
        {
            if (user.PasswordHash is not null) await users.RemovePasswordAsync(user);
            await users.SetLockoutEnabledAsync(user, true);
            await users.SetLockoutEndDateAsync(user, AppUser.DisabledUntil);
            await users.UpdateSecurityStampAsync(user);
        }
        var ids = demo.Select(u => u.Id).ToList();
        foreach (var session in await db.Sessions.Where(s => ids.Contains(s.UserId) && s.RevokedAt == null).ToListAsync(ct))
            session.Revoke(now, "Cuenta de ejemplo deshabilitada en el perfil público");
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Perfil público: se deshabilitaron {Count} cuentas de ejemplo con contraseña conocida.", demo.Count);
    }

    private static async Task BootstrapPlatformAdminAsync(IServiceProvider services, NexoDbContext db, ILogger logger, CancellationToken ct)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var settings = configuration.GetSection("PlatformBootstrap");
        if (!settings.GetValue<bool>("Enabled")) return;
        if (configuration.GetValue<bool>("Seed:Enabled"))
            throw new InvalidOperationException("Desactiva Seed:Enabled para inicializar el superadministrador de producción.");

        var email = settings["Email"] is { Length: > 0 } configured ? configured.Trim().ToLowerInvariant() : DefaultPlatformAdminEmail;
        var fullName = settings["Name"] is { Length: > 0 } name ? name.Trim() : "Cornerstone Develop";
        var users = services.GetRequiredService<UserManager<AppUser>>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("select pg_advisory_xact_lock(hashtext('nexo.platform.bootstrap'))", ct);
        var admins = users.Users.Where(user => user.IsPlatformAdmin);
        if (configuration.GetValue<bool>("Deployment:Public"))
        {
            admins = admins.Where(user => user.CreatedAt != DevSeeder.DemoAccountsCreatedAt
                || user.PasswordHash != null || user.LockoutEnd == null || user.LockoutEnd < AppUser.DisabledUntil);
        }
        if (await admins.AnyAsync(ct))
        {
            if (!await admins.AnyAsync(user => user.Email == email, ct))
                logger.LogWarning("Alta inicial omitida: la base ya tiene un superadministrador distinto.");
            return;
        }
        if (configuration.GetValue<bool>("Deployment:Public")
            && (string.IsNullOrWhiteSpace(settings["Email"]) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)))
            throw new InvalidOperationException("Indica el correo del administrador real.");
        if (await users.FindByEmailAsync(email) is not null || await users.FindByNameAsync(email) is not null)
            throw new InvalidOperationException("El correo inicial ya está registrado. El arranque no cambia los privilegios de cuentas existentes.");

        var password = settings["Password"];
        if (password is not { Length: >= 20 and <= 128 } ||
            !password.Any(char.IsUpper) || !password.Any(char.IsLower) || !password.Any(char.IsDigit) ||
            password.All(char.IsLetterOrDigit) || password.Contains("cornstone", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Configura PlatformBootstrap:Password con una contraseña única de 20 a 128 caracteres, con mayúscula, minúscula, número y símbolo.");

        var admin = AppUser.Create(email, fullName, services.GetRequiredService<TimeProvider>().GetUtcNow());
        admin.IsPlatformAdmin = true;
        var created = await users.CreateAsync(admin, password);
        if (!created.Succeeded) throw new InvalidOperationException("No se pudo crear la cuenta inicial de plataforma. Revisa la configuración del secreto.");
        db.AuditLogs.Add(Nexo.Domain.Common.AuditLog.Create(Nexo.Domain.Common.AuditScope.Platform, Nexo.Domain.Common.AuditCategory.Security, null,
            admin.CreatedAt, null, "Script de instalación", "admin.bootstrapped", $"Creó el superadministrador {admin.FullName}.", "User", admin.Id.ToString(),
            detail: new Nexo.Domain.Common.AuditDetail { Object = admin.FullName, Automatic = false }));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Superadministrador inicial creado. Desactiva el alta inicial y retira el secreto del despliegue.");
    }

    private static async Task SetAppRolePasswordAsync(NexoDbContext db, string password, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Falta Database:AppRolePassword (user-secrets o variable Database__AppRolePassword).");

        // ALTER ROLE no acepta parámetros: la contraseña viaja como parámetro a set_config y se cita con format(%L).
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("select set_config('nexo.app_password', {0}, false)", [password], ct);
            await db.Database.ExecuteSqlRawAsync(
                $"DO $$ BEGIN EXECUTE format('ALTER ROLE {DatabaseOptions.AppRole} WITH LOGIN PASSWORD %L', current_setting('nexo.app_password')); END $$;",
                ct);
            await db.Database.ExecuteSqlRawAsync("select set_config('nexo.app_password', '', false)", ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}

/// <summary>Fábrica para <c>dotnet ef</c>. Usa la variable NEXO_DESIGN_CONNECTION o una cadena local sin contraseña.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<NexoDbContext>
{
    public NexoDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("NEXO_DESIGN_CONNECTION") ?? "Host=localhost;Database=nexo_design";
        var options = new DbContextOptionsBuilder<NexoDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new NexoDbContext(options, null, bypassTenant: true);
    }
}
