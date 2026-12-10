using Nexo.Domain.Common;

namespace Nexo.Domain.Platform;

/// <summary>Registro técnico de excepciones 500 para priorización y auditoría de plataforma.</summary>
public sealed class ServerError : Entity
{
    private ServerError() { }

    public DateTimeOffset OccurredAt { get; private set; }
    public string Endpoint { get; private set; } = "";
    public int Code { get; private set; }
    public string Message { get; private set; } = "";
    public Guid? CompanyId { get; private set; }
    public Guid? UserId { get; private set; }

    public static ServerError Create(DateTimeOffset at, string endpoint, string message, Guid? companyId, Guid? userId) => new()
    {
        OccurredAt = at,
        Endpoint = endpoint,
        Code = 500,
        Message = message,
        CompanyId = companyId,
        UserId = userId,
    };
}
