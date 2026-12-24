using Microsoft.AspNetCore.Identity;

namespace Nexo.Infrastructure.Identity;

/// <summary>
/// Cuenta de acceso (ASP.NET Core Identity). La cuenta es global: el rol y los permisos se definen por empresa en
/// <see cref="Nexo.Domain.Identity.CompanyMembership"/>. El superadministrador no tiene membresías.
/// </summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = "";
    public bool IsPlatformAdmin { get; set; }
    public Guid? LastCompanyId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }

    // Datos de perfil que la persona edita (Mi perfil).
    public string? IdNumber { get; set; }
    public string? JobTitle { get; set; }
    public string? City { get; set; }
    public bool EmailNotifications { get; set; } = true;
    public DateOnly? BirthDate { get; set; }
    /// <summary>Foto recién subida, como <c>data:</c>. Al pasar a S3 queda en <see cref="ProfilePhotoKey"/>.</summary>
    public string? ProfilePhoto { get; set; }
    public string? ProfilePhotoKey { get; set; }
    public string? ProfileSignature { get; set; }
    public string? ProfileNotifications { get; set; }
    public string? PhoneVerification { get; set; }
    public DateTimeOffset? WhatsAppVerifiedAt { get; set; }

    /// <summary>Cuándo aceptó los términos de uso y la política de privacidad. Vacío en las cuentas anteriores a la activación guiada.</summary>
    public DateTimeOffset? TermsAcceptedAt { get; set; }

    /// <summary>Fin de bloqueo que marca una cuenta deshabilitada de forma indefinida, distinta del bloqueo por intentos fallidos.</summary>
    public static readonly DateTimeOffset DisabledUntil = new(9999, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public bool IsDisabled => LockoutEnd is { } end && end >= DisabledUntil;

    public string Initials
    {
        get
        {
            var parts = FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length switch
            {
                0 => "?",
                1 => parts[0][..1].ToUpperInvariant(),
                _ => string.Concat(parts[0][0], parts[1][0]).ToUpperInvariant(),
            };
        }
    }

    public static AppUser Create(string email, string fullName, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        UserName = email.Trim().ToLowerInvariant(),
        Email = email.Trim().ToLowerInvariant(),
        EmailConfirmed = true,
        FullName = fullName.Trim(),
        CreatedAt = now,
        LockoutEnabled = true,
    };
}

public static class NexoClaims
{
    public const string Subject = "sub";
    public const string SessionId = "sid";
    public const string CompanyId = "company_id";
    public const string Role = "role";
    public const string PlatformAdmin = "platform_admin";
    public const string SupportGrant = "support_grant";
    public const string SupportReason = "support_reason";
    public const string SupportTicket = "support_ticket";
    public const string SupportStart = "support_start";
    public const string SupportEnd = "support_end";
    public const string SupportReadOnly = "support_read_only";
    public const string Name = "name";
    public const string Email = "email";
}

public static class NexoPolicies
{
    public const string PlatformAdmin = "PlatformAdmin";
    public const string CommercialLookups = "CommercialLookups";

    /// <summary>Cualquier miembro con empresa activa (por ejemplo, para ver y cerrar las visitas que tiene asignadas).</summary>
    public const string CompanyMember = "CompanyMember";
    public const string OwnerOrAdministrator = "PropietarioOAdministrador";
    public const string CompanyAdministrator = "AdministradorEmpresa";
}
