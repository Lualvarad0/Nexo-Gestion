using FluentValidation;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;

namespace Nexo.Application.Identity;

public sealed record ClientInfo(string? UserAgent, string? IpAddress)
{
    public static readonly ClientInfo Unknown = new(null, null);
}

public sealed record LoginCommand(string Email, string Password, Guid? CompanyId, string? TotpCode)
{
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

public sealed record RefreshCommand(string RefreshToken)
{
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

public sealed record LogoutCommand(string? RefreshToken);

public sealed record SwitchCompanyCommand(Guid CompanyId)
{
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

public sealed record GetSessionQuery;

/// <summary>Activa la cuenta. <paramref name="Account"/> solo hace falta si la persona aún no tiene cuenta; si ya tiene, basta su contraseña actual.</summary>
public sealed record AcceptInvitationCommand(string Token, string Password, NewAccount? Account = null)
{
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

public sealed record NewAccount(string FirstName, string LastName, string Phone, bool AcceptTerms);

/// <summary>Duración del acceso de soporte. Se lee de la sección «Support» de la configuración.</summary>
public sealed class SupportOptions
{
    public const string Section = "Support";

    public int DurationMinutes { get; set; } = 60;
    public int ExtensionMinutes { get; set; } = 15;
    /// <summary>Tope desde que empezó, contando las ampliaciones.</summary>
    public int MaximumMinutes { get; set; } = 240;
    /// <summary>Correo al propietario al abrir y al cerrar.</summary>
    public bool NotifyOwner { get; set; } = true;
}

public sealed record StartSupportAccessCommand(string Reason, string? Ticket, bool AsOwner = false)
{
    public Guid CompanyId { get; init; }
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

/// <summary>Suma <see cref="SupportOptions.ExtensionMinutes"/> al acceso de soporte abierto en esta sesión.</summary>
public sealed record ExtendSupportAccessCommand;

/// <summary>Cierra el acceso de soporte de esta sesión. La sesión de Plataforma no se toca.</summary>
public sealed record EndSupportAccessCommand;

/// <summary>Vuelve al acceso que el superadministrador ya tiene abierto.</summary>
public sealed record ResumeSupportAccessCommand
{
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

/// <summary>Acceso de soporte abierto por quien consulta, si lo hay, y cuánto dura uno nuevo.</summary>
public sealed record OpenSupportQuery;

public sealed record SupportStatus(SupportActivity? Open, int DurationMinutes, DateTimeOffset ServerNow);

public sealed record SupportActivity(Guid GrantId, string CompanyName, string Reason, string? Ticket, DateTimeOffset StartedAt, DateTimeOffset ExpiresAt,
    int Reads, int Changes);

public sealed record TwoFactorSetupQuery;

public sealed record TwoFactorSetup(string SharedKey, string AuthenticatorUri);

public sealed record EnableTwoFactorCommand(string Code);

public sealed record SessionUser(Guid Id, string FullName, string Email, string Initials, bool IsPlatformAdmin, bool TwoFactorEnabled, string? Photo = null);

public sealed record WorkspaceDto(
    Guid Id, string Name, string Slug, CompanyRole Role, string RoleName, string LogoInitials, string LogoBackground, CompanyStatus Status);

public sealed record CurrentWorkspace(
    Guid Id, string Name, string Slug, string LogoInitials, string LogoBackground, CompanyRole? Role, string RoleName,
    decimal CardSurchargePercent, string TimeZone, string Currency, string? City, int BranchCount,
    IReadOnlyList<PlanModule> Features);

public sealed record SupportInfo(Guid GrantId, string Reason, string? Ticket, DateTimeOffset StartedAt, DateTimeOffset ExpiresAt, bool AsOwner = false,
    int ExtensionMinutes = 15, int RemainingSeconds = 0, bool ReadOnly = true);

public sealed record SessionDto(
    SessionUser User, IReadOnlyList<WorkspaceDto> Workspaces, CurrentWorkspace? Workspace, IReadOnlyList<string> Permissions,
    SupportInfo? Support, bool CountOnly = false, SessionRules? Rules = null);

/// <summary>Reglas de la plataforma que aplica el navegador: verificación en dos pasos pendiente, cierre por inactividad y preferencias.</summary>
public sealed record SessionRules(bool MustEnableTwoFactor, DateOnly? TwoFactorFrom, int? IdleMinutes, Platform.PlatformPreferences? Preferences);

/// <summary>
/// Resultado de autenticación. <see cref="RefreshToken"/> es nulo cuando el refresh token no cambió (reintento dentro del
/// margen de rotación): la cookie existente sigue siendo la vigente.
/// </summary>
public sealed record AuthResult(
    string AccessToken, DateTimeOffset AccessTokenExpiresAt, string? RefreshToken, DateTimeOffset RefreshTokenExpiresAt, SessionDto Session);

public static class RoleNames
{
    public static string Spanish(CompanyRole role) => role switch
    {
        CompanyRole.CompanyOwner => "Propietario de empresa",
        CompanyRole.CompanyAdmin => "Administrador de empresa",
        CompanyRole.GeneralManager => "Gerente general",
        CompanyRole.Supervisor => "Supervisor",
        CompanyRole.Sales => "Ventas",
        CompanyRole.Inventory => "Inventario",
        CompanyRole.Technician => "Técnico",
        CompanyRole.FieldStaff => "Personal de campo",
        CompanyRole.ReadOnly => "Consulta",
        _ => role.ToString(),
    };
}

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("Ingresa tu correo.").EmailAddress().WithMessage("El correo no es válido.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Ingresa tu contraseña.");
    }
}

internal sealed class AcceptInvitationValidator : AbstractValidator<AcceptInvitationCommand>
{
    public AcceptInvitationValidator()
    {
        RuleFor(x => x.Token).NotEmpty().WithMessage("El enlace de invitación no es válido.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Escribe tu contraseña.").MaximumLength(200);
        When(x => x.Account is not null, () =>
        {
            RuleFor(x => x.Password).NewPassword();
            RuleFor(x => x.Account!.FirstName).NotEmpty().WithMessage("Escribe tu nombre.").MaximumLength(60).OverridePropertyName("firstName");
            RuleFor(x => x.Account!.LastName).NotEmpty().WithMessage("Escribe tu apellido.").MaximumLength(59).OverridePropertyName("lastName");
            RuleFor(x => x.Account!.Phone).Must(phone => Domain.Customers.Customer.NormalizeMobile(phone) is not null)
                .WithMessage("Escribe un celular válido, por ejemplo 09 9999 9999.").OverridePropertyName("phone");
            RuleFor(x => x.Account!.AcceptTerms).Equal(true).WithMessage("Acepta los términos para continuar.").OverridePropertyName("terms");
        });
    }
}

internal static class PasswordRules
{
    /// <summary>Reglas de una contraseña nueva; la pantalla de activación muestra las mismas.</summary>
    public static IRuleBuilderOptions<T, string> NewPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .MinimumLength(10).WithMessage("La contraseña debe tener al menos 10 caracteres.")
        .Matches("[A-Z]").WithMessage("Incluye al menos una mayúscula.")
        .Matches("[a-z]").WithMessage("Incluye al menos una minúscula.")
        .Matches("[0-9]").WithMessage("Incluye al menos un número.")
        .Matches(@"[\p{P}\p{S}]").WithMessage("Incluye al menos un símbolo.");
}

internal sealed class StartSupportAccessValidator : AbstractValidator<StartSupportAccessCommand>
{
    public StartSupportAccessValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("El motivo es obligatorio para acceder.").MaximumLength(500);
        RuleFor(x => x.Ticket).MaximumLength(40);
    }
}

internal sealed class EnableTwoFactorValidator : AbstractValidator<EnableTwoFactorCommand>
{
    public EnableTwoFactorValidator() =>
        RuleFor(x => x.Code).NotEmpty().Matches("^[0-9]{6}$").WithMessage("Ingresa el código de 6 dígitos de tu aplicación.");
}
