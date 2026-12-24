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

public sealed record InvitationPreviewQuery(string Token);

public sealed record InvitationPreview(string CompanyName, string Email, string FullName, string RoleName, bool AccountExists,
    string LogoInitials, string LogoBackground, DateTimeOffset ExpiresAt, string? Message);

public sealed record AcceptInvitationCommand(string Token, string FullName, string Password)
{
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

public sealed record StartSupportAccessCommand(string Reason, int DurationMinutes, string? Ticket, bool AsOwner = false, bool ReadOnly = true)
{
    public Guid CompanyId { get; init; }
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

/// <summary>Suma tiempo al acceso de soporte abierto en esta sesión.</summary>
public sealed record ExtendSupportAccessCommand(string Reason, int DurationMinutes);

public sealed record EndSupportAccessCommand
{
    public ClientInfo Client { get; init; } = ClientInfo.Unknown;
}

public sealed record TwoFactorSetupQuery;

public sealed record TwoFactorSetup(string SharedKey, string AuthenticatorUri);

public sealed record EnableTwoFactorCommand(string Code);

public sealed record SessionUser(Guid Id, string FullName, string Email, string Initials, bool IsPlatformAdmin, bool TwoFactorEnabled, string? Photo = null);

public sealed record WorkspaceDto(
    Guid Id, string Name, string Slug, CompanyRole Role, string RoleName, string LogoInitials, string LogoBackground, CompanyStatus Status);

public sealed record CurrentWorkspace(
    Guid Id, string Name, string Slug, string LogoInitials, string LogoBackground, CompanyRole? Role, string RoleName,
    decimal CardSurchargePercent, string TimeZone, string Currency, string? City, int BranchCount);

public sealed record SupportInfo(Guid GrantId, string Reason, string? Ticket, DateTimeOffset ExpiresAt, bool AsOwner = false, bool ReadOnly = true);

public sealed record SessionDto(
    SessionUser User, IReadOnlyList<WorkspaceDto> Workspaces, CurrentWorkspace? Workspace, IReadOnlyList<string> Permissions,
    SupportInfo? Support, bool CountOnly = false);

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
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Escribe tu nombre completo.").MaximumLength(120);
        RuleFor(x => x.Password).NotEmpty().WithMessage("Crea una contraseña.")
            .MinimumLength(10).WithMessage("La contraseña debe tener al menos 10 caracteres.")
            .Matches("[A-Z]").WithMessage("Incluye al menos una mayúscula.")
            .Matches("[a-z]").WithMessage("Incluye al menos una minúscula.")
            .Matches("[0-9]").WithMessage("Incluye al menos un número.");
    }
}

internal sealed class StartSupportAccessValidator : AbstractValidator<StartSupportAccessCommand>
{
    public StartSupportAccessValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("El motivo es obligatorio para acceder.").MaximumLength(500);
        RuleFor(x => x.DurationMinutes).Must(m => m is 30 or 60 or 120)
            .WithMessage("La duración debe ser de 30 minutos, 1 hora o 2 horas.");
        RuleFor(x => x.Ticket).MaximumLength(40);
    }
}

internal sealed class ExtendSupportAccessValidator : AbstractValidator<ExtendSupportAccessCommand>
{
    public ExtendSupportAccessValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Escribe el motivo para ampliar el acceso.").MaximumLength(500);
        RuleFor(x => x.DurationMinutes).Must(m => m is 30 or 60 or 120)
            .WithMessage("La duración debe ser de 30 minutos, 1 hora o 2 horas.");
    }
}

internal sealed class EnableTwoFactorValidator : AbstractValidator<EnableTwoFactorCommand>
{
    public EnableTwoFactorValidator() =>
        RuleFor(x => x.Code).NotEmpty().Matches("^[0-9]{6}$").WithMessage("Ingresa el código de 6 dígitos de tu aplicación.");
}
