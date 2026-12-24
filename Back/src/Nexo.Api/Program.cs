using System.Globalization;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.HttpOverrides;
using Nexo.Api.Common;
using Nexo.Api.Identity;
using Nexo.Api.Modules;
using Nexo.Application.Common;
using Nexo.Infrastructure;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Services;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<Nexo.Application.Search.GlobalSearch>();
builder.Services.AddScoped<Nexo.Application.Support.TicketService>();
builder.Services.AddScoped<Nexo.Application.Support.IAgentesSoporte, SupportAgents>();
builder.Services.AddScoped<SupportEvents>();
builder.Services.AddScoped<Nexo.Api.Identity.ProfileAlertEmail>();
builder.Services.AddSignalR();
builder.Services.AddScoped<HealthMonitor>();
builder.Services.AddScoped<HealthHistory>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<Nexo.Api.Identity.IProfilePhoneSender, Nexo.Api.Identity.DisabledPhoneSender>();
builder.Services.AddScoped<Nexo.Application.Service.EquipmentIntakeService>();
builder.Services.AddScoped<Nexo.Application.Visits.FieldVisits>();
builder.Services.AddScoped<Nexo.Application.Service.PublicQuote>();
builder.Services.AddScoped<Nexo.Application.Service.ServiceBoard>();
builder.Services.AddScoped<Nexo.Application.Service.IntakeReceipts>();
builder.Services.AddScoped<Nexo.Application.Service.IIntakeTransaction, IntakeTransaction>();
builder.Services.AddSingleton<Nexo.Application.Service.IIntakeCryptography, IntakeCryptography>();
builder.Services.AddSingleton<Nexo.Application.Service.IIntakeImages, IntakeImages>();
builder.Services.AddSingleton<Nexo.Application.Service.IIntakeSharing, IntakeSharing>();
builder.Services.AddSingleton<Nexo.Application.Service.IIntakeReceiptRenderer, IntakePdf>();
builder.Services.AddScoped<Nexo.Application.Customers.CustomerDirectory>();
builder.Services.AddScoped<Nexo.Application.Customers.CustomerProfiles>();
builder.Services.AddScoped<Nexo.Application.Customers.DirectoryImport>();

builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture));

ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("es");

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.Converters.Add(new Nexo.Api.Common.TrimmedDecimalConverter());
});

builder.Services.AddExceptionHandler<ConflictExceptionHandler>();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = context =>
{
    var status = context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode;
    if (context.ProblemDetails.Extensions.ContainsKey("code")) return;
    context.ProblemDetails.Title = SpanishProblemTitles.For(status);
    context.ProblemDetails.Detail ??= SpanishProblemTitles.Detail(status);
    if (status >= 500) context.ProblemDetails.Detail = SpanishProblemTitles.Detail(500);
});

builder.Services.AddScoped<NexoSystem>();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (rejected, ct) => await LoginBlockAudit.RecordAsync(rejected.HttpContext, ct);
    o.AddPolicy(AuthEndpoints.LoginRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocido",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimiting:LoginPerMinute", 10),
            Window = TimeSpan.FromMinutes(1),
        }));
    // Activación de cuentas: abrir el enlace, pedir otro y aceptar comparten el mismo cupo por IP.
    o.AddPolicy(AuthEndpoints.ActivationRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocido",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimiting:ActivationPerMinute", 10),
            Window = TimeSpan.FromMinutes(1),
        }));
    o.AddPolicy(Nexo.Api.Modules.PlatformSettings.BackupEndpoints.RateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocido",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("RateLimiting:BackupNoticePerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
    // Enlaces públicos (presupuesto, seguimiento y comprobante compartido): el token viaja en el enlace, así que se limita por IP.
    o.AddPolicy(EquipmentIntakeEndpoints.PublicLinkRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocido",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Configuration.GetValue("RateLimiting:PublicLinksPerMinute", 30),
            Window = TimeSpan.FromMinutes(1),
        }));
});

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(allowedOrigins)
    .WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Authorization", "Content-Type", "X-Client-Type").AllowCredentials()));

builder.Services.AddHealthChecks().AddDbContextCheck<NexoDbContext>("database");
builder.Services.AddOpenApi();

var otlp = builder.Configuration["OpenTelemetry:Endpoint"];
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("nexo-gestion-api"))
    .WithTracing(t =>
    {
        t.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
        if (!string.IsNullOrWhiteSpace(otlp)) t.AddOtlpExporter(e => e.Endpoint = new Uri(otlp));
    })
    .WithMetrics(m =>
    {
        m.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
        if (!string.IsNullOrWhiteSpace(otlp)) m.AddOtlpExporter(e => e.Endpoint = new Uri(otlp));
    });

builder.Services.AddScoped<MessagingAlert>();
builder.Services.AddScoped<VisitMessenger>();
builder.Services.AddScoped<VisitReminderJob>();
builder.Services.AddScoped<PendingPush>();
builder.Services.AddScoped<PendingDigest>();
builder.Services.AddScoped<Nexo.Api.Modules.PlatformSettings.PlatformAlerts>();
builder.Services.AddScoped<PendingDigestRecipient>();
builder.Services.AddScoped<AlertMessages>();
builder.Services.AddScoped<AlertMessageRecipient>();
builder.Services.AddHostedService<OrderNoticeWorker>();
builder.Services.AddHttpClient<Evolution>(c =>
{
    c.BaseAddress = new Uri("http://evolution:8080/");
    c.Timeout = TimeSpan.FromSeconds(15);
});
var app = builder.Build();

// Detrás de nginx: respeta X-Forwarded-For/Proto para la IP real (límite de intentos) y el esquema HTTPS.
// La API no publica puertos: solo la alcanza el proxy de la misma red, por eso se confía en él.
var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
forwarded.KnownIPNetworks.Clear();
forwarded.KnownProxies.Clear();
// Con un túnel (Tailscale Funnel o Cloudflare) delante de nginx hay dos saltos: túnel -> nginx -> API.
forwarded.ForwardLimit = app.Configuration.GetValue("ForwardedHeaders:ForwardLimit", 1);
app.UseForwardedHeaders(forwarded);
app.UseCookiePolicy(new CookiePolicyOptions
{
    MinimumSameSitePolicy = SameSiteMode.Strict,
    HttpOnly = Microsoft.AspNetCore.CookiePolicy.HttpOnlyPolicy.Always,
    Secure = CookieSecurePolicy.Always,
});
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<ServerErrorLoggingMiddleware>();
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing") && app.Configuration.GetValue("Https:Redirect", true))
{
    app.UseHsts();
    app.UseWhen(c => c.Request.Path != "/api/evolution/events"
        && !string.Equals(c.Request.Host.Host, "localhost", StringComparison.OrdinalIgnoreCase), branch => branch.UseHttpsRedirection());
}

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    headers["Cross-Origin-Opener-Policy"] = "same-origin";
    if (!context.Request.Path.StartsWithSegments("/scalar"))
        headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    await next();
});

app.UseSerilogRequestLogging();
app.UseCors();
app.UseAuthentication();
app.UseMiddleware<Nexo.Api.Identity.PlatformSecurityAccess>();
app.UseMiddleware<Nexo.Api.Identity.SupportReadOnlyAccess>();
app.UseMiddleware<Nexo.Api.Modules.InventoryCountAccess>();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    await next();
    if (context.Request.Method is not ("POST" or "PUT" or "PATCH" or "DELETE") ||
        context.Response.StatusCode is < 200 or >= 300 || !context.Request.Path.StartsWithSegments("/api") ||
        context.Request.Path.StartsWithSegments("/api/v1/auth")) return;
    if (context.RequestServices.GetRequiredService<ITenantContext>().CompanyId is not { } company) return;
    var hub = context.RequestServices.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<SupportHub>>();
    try
    {
        await hub.Clients.Group(SupportHub.PendingInbox(company)).SendCoreAsync("PendientesActualizados", []);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "No se pudo refrescar la campana en directo");
    }
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(o => o.WithTitle("Nexo Gestión API"));
}

app.MapHealthChecks("/health");
app.MapGet("/health/live", () => Results.NoContent());
app.MapPost("/api/plataforma/estado/tareas/{id}", (string id,HealthHistory history,Nexo.Application.Common.ICurrentUser actor,CancellationToken ct)=>history.Trigger(id,actor,ct))
    .RequireAuthorization(Nexo.Infrastructure.Identity.NexoPolicies.PlatformAdmin);
app.MapGet("/api/plataforma/estado", (HealthHistory monitor,CancellationToken ct)=>monitor.Report(ct))
    .RequireAuthorization(Nexo.Infrastructure.Identity.NexoPolicies.PlatformAdmin);

var api = app.MapGroup("/api/v1");
api.MapAuth();
api.MapProfile();
app.MapGroup("/api/perfil").WithTags("Mi perfil").RequireAuthorization().MapProfileExtras();
api.MapPlatform();
app.MapCompanyDirectory();
app.MapPlatformAudit();
app.MapPlatformPanel();
api.MapCatalog();
api.MapService();
Evolution.Map(api);
app.MapPost("/api/evolution/events", OrderWebhook.Receive).AllowAnonymous();
api.MapTools();
api.MapInventory();
api.MapCustomers();
api.MapPurchasing();
api.MapCustomerOrders();
api.MapSales();
api.MapVisits();
api.MapCalendar();
api.MapTeam();
api.MapSettings();
api.MapOnboarding();
app.MapGlobalSearch();
app.MapTicketSupport();
app.MapCustomerDirectory();
app.MapEquipmentIntake();
app.MapFieldVisits();
app.MapInventario();
app.MapServiceBoard();
app.MapOwnerHome();

// Previsualización local sin alterar la marca de envío diario ni inicializar datos.
if (args.Contains("--preview-digest"))
{
    if (!app.Environment.IsDevelopment() || app.Services.GetRequiredService<Nexo.Infrastructure.Services.MailServer>().Current.Host != "mailpit" ||
        app.Configuration["App:PublicUrl"] != "http://localhost:8081" || !Console.IsInputRedirected)
        throw new InvalidOperationException("Solo disponible en QA con Mailpit.");
    await using var scope = app.Services.CreateAsyncScope();
    var recipient = scope.ServiceProvider.GetRequiredService<PendingDigestRecipient>();
    var sent = await recipient.SendAsync(Guid.Parse(Console.ReadLine()!), Guid.Parse(Console.ReadLine()!),
        CancellationToken.None, preview: true);
    Console.WriteLine(sent ? "Vista previa enviada a Mailpit." : "Sin pendientes para el resumen.");
    return;
}

// La usa nexo.sh antes de activar S3: guarda, lee y borra un archivo de prueba, sin tocar la base.
if (args.Contains("--probar-fotos"))
{
    var store = app.Services.GetRequiredService<Nexo.Application.Common.IFileStore>();
    var key = $"prueba/{Guid.NewGuid():N}";
    try
    {
        await store.WriteAsync(key, [42], "application/octet-stream", CancellationToken.None);
        if (await store.ReadAsync(key, CancellationToken.None) is not [42]) throw new Nexo.Application.Common.FileStoreException("S3 devolvió otro contenido.");
        await store.CheckAsync(CancellationToken.None);
        await store.DeleteAsync(key);
        Console.WriteLine("FOTOS-OK");
    }
    catch (Nexo.Application.Common.FileStoreException e)
    {
        Console.WriteLine("FOTOS-ERROR " + e.Message);
        Environment.ExitCode = 1;
    }
    return;
}
var bootstrapOnly = args.Contains("--bootstrap-only");
if (bootstrapOnly)
{
    if (!app.Configuration.GetValue<bool>("Deployment:Public") || !Console.IsInputRedirected)
        throw new InvalidOperationException("El alta requiere el perfil público y entrada privada.");
    app.Configuration["PlatformBootstrap:Enabled"] = "true";
    app.Configuration["PlatformBootstrap:Email"] = Console.ReadLine()?.Trim();
    app.Configuration["PlatformBootstrap:Password"] = Console.ReadLine();
}
await DatabaseInitializer.InitializeAsync(app.Services);
if (bootstrapOnly) return;

if (app.Configuration.GetValue("Hangfire:Enabled", true))
{
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<Nexo.Application.Support.CloseResolvedTicketsJob>(
        Nexo.Application.Support.CloseResolvedTicketsJob.Id, job => job.RunAsync(CancellationToken.None), Cron.Daily(6),
        new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil") });
    using(var scope=app.Services.CreateScope())
    {
        var healthDatabase=scope.ServiceProvider.GetRequiredService<NexoDbContext>().Database;
        if(healthDatabase.IsNpgsql() && await healthDatabase.SqlQueryRaw<bool>(
            """select to_regclass('public.system_health_snapshots') is not null as "Value" """).SingleAsync())
            await scope.ServiceProvider.GetRequiredService<HealthHistory>().Deployment(CancellationToken.None);
    }
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<HealthHistory>(
        "platform.health", job=>job.Sample(CancellationToken.None),"*/5 * * * *", new RecurringJobOptions());
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<Nexo.Api.Modules.PlatformSettings.PlatformAlerts>(
        Nexo.Api.Modules.PlatformSettings.PlatformAlerts.Id, job => job.RunAsync(CancellationToken.None), "2-59/5 * * * *", new RecurringJobOptions());
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<MoveFilesJob>(
        MoveFilesJob.Id, job => job.RunAsync(CancellationToken.None), Cron.Minutely(), new RecurringJobOptions());
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<PendingPush>(
        "company.pending-push", job => job.RunAsync(CancellationToken.None), "*/5 * * * *");
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<PendingDigest>(
        "company.pending-digest", job => job.RunAsync(CancellationToken.None), "0 * * * *", new RecurringJobOptions());
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<AlertMessages>(
        AlertMessages.Id, job => job.RunAsync(CancellationToken.None), "10 * * * *", new RecurringJobOptions());
    if (app.Environment.IsDevelopment() && app.Services.GetRequiredService<Nexo.Infrastructure.Services.MailServer>().Current.Host == "mailpit")
        app.Services.GetRequiredService<IBackgroundJobClient>().Enqueue<PendingDigest>(job => job.RunAsync(CancellationToken.None));
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<VisitReminderJob>(
        "visits.reminders", job => job.RunAsync(CancellationToken.None), "0 9-18 * * *",
        new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil") });
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<InvitationRemindersJob>(
        InvitationRemindersJob.Id, job => job.RunAsync(CancellationToken.None), "20 * * * *", new RecurringJobOptions());
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<PlanRulesJob>(
        PlanRulesJob.Id, job => job.RunAsync(CancellationToken.None), "5 * * * *", new RecurringJobOptions());
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<ExpireInvitationsJob>(
        ExpireInvitationsJob.Id, job => job.RunAsync(CancellationToken.None), Cron.Daily(6),
        new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil") });
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<PurgeExpiredTestCompaniesJob>(
        PurgeExpiredTestCompaniesJob.Id, job => job.RunAsync(CancellationToken.None), Cron.Daily(5),
        new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil") });
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<Nexo.Infrastructure.Identity.SupportSessions>(
        Nexo.Infrastructure.Identity.SupportSessions.Id, job => job.RunAsync(CancellationToken.None), Cron.Minutely(), new RecurringJobOptions());
    app.Services.GetRequiredService<IRecurringJobManager>().AddOrUpdate<AuditIntegrity>(
        AuditIntegrity.Id, job => job.RunAsync(CancellationToken.None), Cron.Daily(3),
        new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil") });
}

app.Run();

public partial class Program;
