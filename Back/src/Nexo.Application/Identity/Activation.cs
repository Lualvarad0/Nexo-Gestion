using FluentValidation;
using Nexo.Application.Common;
using Nexo.Domain.Common;

namespace Nexo.Application.Identity;

/// <summary>Qué pasa con el enlace de activación. Fuera de Valid no se devuelve ningún dato de la invitación.</summary>
public enum ActivationState
{
    Valid,
    Expired,
    Used,
    /// <summary>Se reenvió la invitación (sirve el enlace más reciente) o se revocó.</summary>
    Replaced,
    Invalid,
}

public sealed record OpenActivationQuery(string Token);

public sealed record ActivationView(ActivationState State, string SupportEmail, ActivationInvitation? Invitation);

public sealed record ActivationInvitation(string CompanyName, string LogoInitials, string LogoBackground, string Email, string FirstName, string LastName,
    string RoleName, bool IsOwner, bool AccountExists, string InvitedBy, DateTimeOffset ExpiresAt, string? Message);

/// <summary>Pide un enlace nuevo. El correo solo hace falta cuando el enlace no se reconoce.</summary>
public sealed record RequestActivationLinkCommand(string? Token, string? Email);

/// <summary>Atiende la solicitud en segundo plano para que la respuesta tarde lo mismo exista o no la invitación.</summary>
public interface IActivationLinkRequests
{
    void Queue(RequestActivationLinkCommand request);
}

internal sealed class RequestActivationLinkHandler(IActivationLinkRequests requests) : IHandler<RequestActivationLinkCommand, Done>
{
    public Task<Result<Done>> Handle(RequestActivationLinkCommand c, CancellationToken ct)
    {
        requests.Queue(c);
        return Task.FromResult<Result<Done>>(new Done());
    }
}

internal sealed class RequestActivationLinkValidator : AbstractValidator<RequestActivationLinkCommand>
{
    public RequestActivationLinkValidator()
    {
        RuleFor(x => x.Token).MaximumLength(200);
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().WithMessage("Escribe un correo válido.").When(x => !string.IsNullOrWhiteSpace(x.Email));
    }
}
