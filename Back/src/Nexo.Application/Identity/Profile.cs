using FluentValidation;

namespace Nexo.Application.Identity;

public sealed record ProfileMembership(Guid CompanyId, string Company, string Role, IReadOnlyList<string> Branches, bool Current);

public sealed record ProfileSession(Guid Id, string Device, string? IpAddress, DateTimeOffset StartedAt, DateTimeOffset LastActiveAt, bool Current);

/// <summary>Datos de la persona que inició sesión: lo que puede editar, sus empresas y sus sesiones abiertas.</summary>
public sealed record ProfileDto(
    Guid Id, string FullName, string Email, string Initials, string? IdNumber, string? Phone, string? JobTitle, string? City,
    bool EmailNotifications, bool TwoFactorEnabled, bool IsPlatformAdmin, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt,
    IReadOnlyList<ProfileMembership> Memberships, IReadOnlyList<ProfileSession> Sessions, DateOnly? BirthDate, string? Photo = null, string? Signature = null, bool WhatsAppVerified = false);

public sealed record GetProfileQuery;

public sealed record UpdateProfileCommand(string FullName, string? City, bool EmailNotifications,
    DateOnly? BirthDate = null);

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword);

public sealed record RevokeSessionCommand(Guid SessionId);

/// <summary>Cierra todas las sesiones abiertas menos la actual (por ejemplo, tras perder un celular).</summary>
public sealed record RevokeOtherSessionsCommand;

internal sealed class UpdateProfileValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Escribe tu nombre completo.").MaximumLength(120);
        RuleFor(x => x.City).MaximumLength(80);
        RuleFor(x => x.BirthDate).Must(d => d is null || (d.Value.Year >= 1900 && d.Value <= DateOnly.FromDateTime(DateTime.Today))).WithMessage("Revisa la fecha de nacimiento.");
    }
}

internal sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().WithMessage("Escribe tu contraseña actual.");
        RuleFor(x => x.NewPassword).NotEmpty().WithMessage("Escribe la nueva contraseña.")
            .MinimumLength(10).WithMessage("La contraseña debe tener al menos 10 caracteres.")
            .Matches("[A-Z]").WithMessage("Incluye al menos una mayúscula.")
            .Matches("[a-z]").WithMessage("Incluye al menos una minúscula.")
            .Matches("[0-9]").WithMessage("Incluye al menos un número.")
            .Matches(@"[\p{P}\p{S}]").WithMessage("Incluye al menos un símbolo.")
            .NotEqual(x => x.CurrentPassword).WithMessage("La nueva contraseña debe ser distinta de la actual.");
    }
}
