using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Nexo.Application.Common;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;
using Nexo.Infrastructure.Seeding;
using Nexo.Infrastructure.Services;

namespace Nexo.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var ownerConnection = configuration.GetConnectionString("Nexo")
            ?? throw new InvalidOperationException("Falta ConnectionStrings:Nexo (user-secrets o variable ConnectionStrings__Nexo).");
        var database = configuration.GetSection(DatabaseOptions.Section).Get<DatabaseOptions>() ?? new DatabaseOptions();
        var appConnection = DatabaseOptions.AppConnectionString(ownerConnection, database.AppRolePassword);

        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.Section));
        services.Configure<SeedOptions>(configuration.GetSection(SeedOptions.Section));
        services.Configure<AppOptions>(configuration.GetSection(AppOptions.Section));
        services.AddOptions<JwtOptions>().Bind(configuration.GetSection(JwtOptions.Section))
            .Validate(o => o.SigningKey.Length >= 32, "Jwt:SigningKey debe tener al menos 32 caracteres (user-secrets o Jwt__SigningKey).")
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddScoped<HttpCurrentUser>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<HttpCurrentUser>());
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<HttpCurrentUser>());

        // Persistencia: contexto de empresa (nexo_app + RLS) y contexto de sistema (propietario).
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<TenantConnectionInterceptor>();
        services.AddDbContext<NexoDbContext>((sp, options) => Configure(options, appConnection)
            .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>(), sp.GetRequiredService<TenantConnectionInterceptor>()));
        services.AddScoped<Nexo.Application.Team.IInvitationQuotaLock, Nexo.Infrastructure.Services.InvitationQuotaLock>();
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<NexoDbContext>());
        services.AddScoped<ISystemDbContext>(sp =>
        {
            var options = Configure(new DbContextOptionsBuilder<NexoDbContext>(), ownerConnection)
                .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
            return new NexoDbContext((DbContextOptions<NexoDbContext>)options.Options, null, bypassTenant: true);
        });

        // Identidad: cuentas globales en el contexto de sistema; roles y permisos por empresa.
        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 10;
                o.Password.RequireDigit = true;
                o.Password.RequireLowercase = true;
                o.Password.RequireUppercase = true;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.AllowedForNewUsers = true;
                o.Lockout.MaxFailedAccessAttempts = Nexo.Application.Platform.SecuritySettings.UnsavedAttempts;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddErrorDescriber<SpanishIdentityErrorDescriber>()
            .AddDefaultTokenProviders();
        services.AddScoped<IUserStore<AppUser>>(sp =>
            new UserOnlyStore<AppUser, NexoDbContext, Guid>((NexoDbContext)sp.GetRequiredService<ISystemDbContext>()));

        var keysPath = configuration["DataProtection:KeysPath"];
        var dataProtection = services.AddDataProtection().SetApplicationName("nexo-gestion");
        if (!string.IsNullOrWhiteSpace(keysPath)) dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));

        services.AddScoped<AccessTokenFactory>();
        services.AddScoped<SessionIssuer>();
        services.AddScoped<SessionValidator>();
        services.AddScoped<SupportSessions>();
        // Lo guardado en Configuración › Modo soporte manda sobre el archivo de configuración.
        services.AddOptions<Nexo.Application.Identity.SupportOptions>().Bind(configuration.GetSection(Nexo.Application.Identity.SupportOptions.Section))
            .PostConfigure<Nexo.Application.Platform.IPlatformSettings>((options, settings) =>
            {
                if (!settings.IsSaved<Nexo.Application.Platform.SupportSettings>()) return;
                var saved = settings.Read<Nexo.Application.Platform.SupportSettings>();
                (options.DurationMinutes, options.MaximumMinutes, options.NotifyOwner) = (saved.DefaultMinutes, saved.MaximumHours * 60, saved.NotifyOwner);
            })
            .Validate(o => o.DurationMinutes > 0 && o.ExtensionMinutes > 0 && o.MaximumMinutes >= o.DurationMinutes, "La duración del modo soporte no es válida.").ValidateOnStart();
        services.AddSingleton<ISecureTokens, SecureTokens>();
        services.AddScoped<IAppLinks, AppLinks>();
        services.AddSingleton<Nexo.Application.Identity.IActivationLinkRequests, ActivationLinkRequests>();
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.Section));
        services.AddSingleton<PlatformSettingsStore>();
        services.AddSingleton<Nexo.Application.Platform.IPlatformSettings>(sp => sp.GetRequiredService<PlatformSettingsStore>());
        services.AddSingleton<MailServer>();
        services.AddScoped<PasswordConfirmation>();
        services.AddSingleton<NewDeviceNotice>();
        services.AddScoped<IEmailSender, EmailSender>();
        services.AddSingleton<Nexo.Application.Emails.ITemplateMailer, TemplateMailer>();
        services.Configure<EmailVerificationOptions>(configuration.GetSection(EmailVerificationOptions.Section));
        services.AddSingleton<IEmailDomainVerifier, DnsEmailDomainVerifier>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<Nexo.Application.Service.IReceptionSignature, ReceptionSignature>();
        services.AddScoped<DevSeeder>();
        services.AddScoped<ExpireInvitationsJob>();
        services.AddScoped<InvitationRemindersJob>();
        services.AddScoped<PlanRulesJob>();
        services.Configure<FileStoreOptions>(configuration.GetSection(FileStoreOptions.Section));
        services.AddSingleton<IFileStore, S3FileStore>();
        services.AddScoped<MoveFilesJob>();
        services.AddScoped<AuditIntegrity>();
        services.AddScoped<Nexo.Application.Platform.IAuditBoard, AuditBoard>();
        services.AddScoped<Nexo.Application.Platform.IAuditIntegrity>(sp => sp.GetRequiredService<AuditIntegrity>());

        services.AddHandlersFrom(typeof(DependencyInjection).Assembly);
        services.AddApplication();

        AddAuthentication(services, configuration);

        if (configuration.GetValue("Hangfire:Enabled", true))
        {
            services.AddHangfire(c => c
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(ownerConnection),
                    new PostgreSqlStorageOptions { SchemaName = "hangfire", PrepareSchemaIfNecessary = true }));
            services.AddHangfireServer(o => o.WorkerCount = 2);
        }

        return services;
    }

    private static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connection) =>
        options.UseNpgsql(connection, npgsql => npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .UseSnakeCaseNamingConvention();

    private static void AddAuthentication(IServiceCollection services, IConfiguration configuration)
    {
        var jwt = configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = jwt.Key(),
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = NexoClaims.Name,
                    RoleClaimType = NexoClaims.Role,
                };
                o.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        if (context.HttpContext.Request.Path.StartsWithSegments("/hubs/soporte") &&
                            context.Request.Query.TryGetValue("access_token", out var token))
                            context.Token = token.ToString();
                        return Task.CompletedTask;
                    },
                    // Revocación inmediata: cada access token debe pertenecer a una sesión vigente.
                    OnTokenValidated = async context =>
                    {
                        var principal = context.Principal!;
                        var valid = Guid.TryParse(principal.FindFirst(NexoClaims.SessionId)?.Value, out var sessionId);
                        Guid? companyId = Guid.TryParse(principal.FindFirst(NexoClaims.CompanyId)?.Value, out var c) ? c : null;
                        if (valid)
                        {
                            var validator = context.HttpContext.RequestServices.GetRequiredService<SessionValidator>();
                            valid = await validator.IsValidAsync(sessionId, companyId, context.HttpContext.RequestAborted);
                        }
                        if (!valid) context.Fail("La sesión ya no está vigente.");
                    },
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(NexoPolicies.PlatformAdmin, p => p.RequireAuthenticatedUser().RequireClaim(NexoClaims.PlatformAdmin, "true"))
            // Listas de productos y ubicaciones para elegir en formularios de inventario, compras, pedidos y ventas.
            .AddPolicy(NexoPolicies.CommercialLookups, p => p.RequireAssertion(ctx =>
                ctx.User.FindFirst(NexoClaims.CompanyId) is not null &&
                (ctx.User.FindFirst(NexoClaims.SupportGrant) is not null ||
                 (
                  new[] { Nexo.Domain.Identity.Module.Inventory, Nexo.Domain.Identity.Module.Purchases, Nexo.Domain.Identity.Module.CustomerOrders, Nexo.Domain.Identity.Module.Sales, Nexo.Domain.Identity.Module.Visits }
                      .Any(m => HttpCurrentUser.HasPermission(ctx.User, m, Nexo.Domain.Identity.PermissionAction.View))))))
            .AddPolicy(NexoPolicies.CompanyMember, p => p.RequireAuthenticatedUser().RequireClaim(NexoClaims.CompanyId))
            .AddPolicy(NexoPolicies.CompanyAdministrator, p => p.RequireAuthenticatedUser().RequireClaim(NexoClaims.CompanyId)
                .RequireClaim(NexoClaims.Role, nameof(Nexo.Domain.Identity.CompanyRole.CompanyOwner), nameof(Nexo.Domain.Identity.CompanyRole.CompanyAdmin))
                .RequireAssertion(ctx => !ctx.User.HasClaim(c => c.Type == NexoClaims.SupportGrant)))
            .AddPolicy(NexoPolicies.OwnerOrAdministrator, p => p.RequireAuthenticatedUser().RequireClaim(NexoClaims.CompanyId)
                .RequireClaim(NexoClaims.Role, nameof(Nexo.Domain.Identity.CompanyRole.CompanyOwner), nameof(Nexo.Domain.Identity.CompanyRole.CompanyAdmin))
                .RequireAssertion(ctx => !ctx.User.HasClaim(c => c.Type == NexoClaims.SupportGrant)));
        services.AddMemoryCache();
        services.AddSingleton<CompanyModules>();
        services.AddSingleton<ICompanyModuleCache>(sp => sp.GetRequiredService<CompanyModules>());
        services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
    }
}
