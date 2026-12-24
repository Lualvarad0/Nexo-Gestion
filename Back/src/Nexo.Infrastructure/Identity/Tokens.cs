using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Domain.Identity;

namespace Nexo.Infrastructure.Identity;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "nexo-gestion";
    public string Audience { get; set; } = "nexo-gestion";

    /// <summary>Clave HMAC de al menos 32 bytes. Se define en user-secrets o variable de entorno <c>Jwt__SigningKey</c>.</summary>
    public string SigningKey { get; set; } = "";

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 14;

    public SymmetricSecurityKey Key() => new(Encoding.UTF8.GetBytes(SigningKey));
}

internal sealed class SecureTokens : ISecureTokens
{
    public (string Token, string Hash) Generate()
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        return (token, Hash(token));
    }

    public string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

internal sealed class AccessTokenFactory(IOptions<JwtOptions> options, TimeProvider clock)
{
    public (string Token, DateTimeOffset ExpiresAt) Create(AppUser user, UserSession session, CompanyRole? role, IReadOnlyList<string> permissions, SupportInfo? support = null)
    {
        var o = options.Value;
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(o.AccessTokenMinutes);
        if (session.SupportGrantId is not null && session.ExpiresAt < expires) expires = session.ExpiresAt;

        var claims = new Dictionary<string, object>
        {
            [NexoClaims.Subject] = user.Id.ToString(),
            [NexoClaims.SessionId] = session.Id.ToString(),
            [NexoClaims.Name] = user.FullName,
            [NexoClaims.Email] = user.Email ?? "",
        };
        if (session.CompanyId is { } companyId) claims[NexoClaims.CompanyId] = companyId.ToString();
        if (role is { } r) claims[NexoClaims.Role] = r.ToString();
        if (role is not null || session.SupportGrantId is not null)
            claims[HttpCurrentUser.PermissionsClaim] = string.Join(' ', permissions);
        if (session.SupportGrantId is { } grant)
        {
            claims[NexoClaims.SupportGrant] = grant.ToString();
            claims[NexoClaims.SupportReadOnly] = "true";
            if (support is not null)
            {
                // El motivo completo está en la base; aquí se recorta para que la cabecera no crezca sin límite.
                claims[NexoClaims.SupportReason] = support.Reason.Length > 120 ? support.Reason[..120] : support.Reason;
                if (support.Ticket is not null) claims[NexoClaims.SupportTicket] = support.Ticket;
                claims[NexoClaims.SupportStart] = support.StartedAt.ToUnixTimeSeconds();
                claims[NexoClaims.SupportEnd] = support.ExpiresAt.ToUnixTimeSeconds();
            }
        }
        if (user.IsPlatformAdmin && session.CompanyId is null) claims[NexoClaims.PlatformAdmin] = "true";

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = o.Issuer,
            Audience = o.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(o.Key(), SecurityAlgorithms.HmacSha256),
        });
        return (token, expires);
    }
}
