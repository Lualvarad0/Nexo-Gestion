using Nexo.Api.Common;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Domain.Common;

namespace Nexo.Api.Identity;

/// <summary>
/// Autenticación. El cliente web recibe el refresh token en una cookie HttpOnly; el cliente móvil (cabecera
/// <c>X-Client-Type: mobile</c>) lo recibe en el cuerpo y lo envía en el cuerpo al renovar.
/// </summary>
public static class AuthEndpoints
{
    public const string RefreshCookie = "nexo_refresh";
    public const string LoginRateLimit = "login";
    public const string ActivationRateLimit = "activation";

    public sealed record AuthResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string? RefreshToken, SessionDto Session);

    public sealed record RefreshRequest(string? RefreshToken);

    public static RouteGroupBuilder MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Autenticación");

        auth.MapPost("/login", async (LoginCommand body, HttpContext http, IHandler<LoginCommand, AuthResult> handler, CancellationToken ct) =>
            Respond(await handler.Handle(body with { Client = Client(http) }, ct), http)).RequireRateLimiting(LoginRateLimit);

        auth.MapPost("/refresh", async (RefreshRequest? body, HttpContext http, IHandler<RefreshCommand, AuthResult> handler,
            CancellationToken ct) =>
        {
            var token = IsMobile(http) ? body?.RefreshToken : http.Request.Cookies[RefreshCookie];
            var result = await handler.Handle(new RefreshCommand(token ?? "") { Client = Client(http) }, ct);
            if (result.IsFailure && !IsMobile(http)) ClearCookie(http);
            return Respond(result, http);
        }).RequireRateLimiting(LoginRateLimit);

        auth.MapPost("/logout", async (RefreshRequest? body, HttpContext http, IHandler<LogoutCommand, Done> handler, CancellationToken ct) =>
        {
            var token = IsMobile(http) ? body?.RefreshToken : http.Request.Cookies[RefreshCookie];
            await handler.Handle(new LogoutCommand(token), ct);
            ClearCookie(http);
            return TypedResults.NoContent();
        });

        auth.MapGet("/session", (IHandler<GetSessionQuery, SessionDto> handler, CancellationToken ct) => handler.Run(new GetSessionQuery(), ct))
            .RequireAuthorization();

        auth.MapPost("/switch-company", async (SwitchCompanyCommand body, HttpContext http,
                IHandler<SwitchCompanyCommand, AuthResult> handler, CancellationToken ct) =>
            Respond(await handler.Handle(body with { Client = Client(http) }, ct), http))
            .RequireAuthorization();

        // El token viaja en el cuerpo para que no quede en los registros del servidor.
        auth.MapPost("/invitations/open", (OpenActivationQuery body, IHandler<OpenActivationQuery, ActivationView> handler, CancellationToken ct) =>
            handler.Run(body, ct)).RequireRateLimiting(ActivationRateLimit);

        auth.MapPost("/invitations/request-link", (RequestActivationLinkCommand body, IHandler<RequestActivationLinkCommand, Done> handler,
            CancellationToken ct) => handler.Run(body, ct)).RequireRateLimiting(ActivationRateLimit);

        auth.MapPost("/invitations/accept", async (AcceptInvitationCommand body, HttpContext http,
                IHandler<AcceptInvitationCommand, AuthResult> handler, CancellationToken ct) =>
            Respond(await handler.Handle(body with { Client = Client(http) }, ct), http))
            .RequireRateLimiting(ActivationRateLimit);

        auth.MapAlertEmailConfirmation();

        auth.MapPost("/support/end", async (HttpContext http, IHandler<EndSupportAccessCommand, AuthResult> handler, CancellationToken ct) =>
            Respond(await handler.Handle(new EndSupportAccessCommand { Client = Client(http) }, ct), http))
            .RequireAuthorization();

        auth.MapPost("/support/extend", async (ExtendSupportAccessCommand body, HttpContext http,
                IHandler<ExtendSupportAccessCommand, AuthResult> handler, CancellationToken ct) => Respond(await handler.Handle(body, ct), http))
            .RequireAuthorization();

        auth.MapGet("/2fa/setup", (IHandler<TwoFactorSetupQuery, TwoFactorSetup> handler, CancellationToken ct) =>
            handler.Run(new TwoFactorSetupQuery(), ct)).RequireAuthorization();
        auth.MapPost("/2fa/enable", (EnableTwoFactorCommand body, IHandler<EnableTwoFactorCommand, Done> handler, CancellationToken ct) =>
            handler.Run(body, ct)).RequireAuthorization();

        return api;
    }

    public static IResult Respond(Result<AuthResult> result, HttpContext http)
    {
        if (result.IsFailure) return result.Error!.ToProblem();
        var auth = result.Value;
        var mobile = IsMobile(http);
        if (!mobile && auth.RefreshToken is not null)
        {
            http.Response.Cookies.Append(RefreshCookie, auth.RefreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = "/api/v1/auth",
                Expires = auth.RefreshTokenExpiresAt,
                IsEssential = true,
            });
        }
        return TypedResults.Ok(new AuthResponse(auth.AccessToken, auth.AccessTokenExpiresAt, mobile ? auth.RefreshToken : null, auth.Session));
    }

    public static ClientInfo Client(HttpContext http) =>
        new(http.Request.Headers.UserAgent.ToString(), http.Connection.RemoteIpAddress?.ToString());

    private static bool IsMobile(HttpContext http) =>
        string.Equals(http.Request.Headers["X-Client-Type"], "mobile", StringComparison.OrdinalIgnoreCase);

    private static void ClearCookie(HttpContext http) =>
        http.Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = "/api/v1/auth", Secure = true, SameSite = SameSiteMode.Strict });
}
