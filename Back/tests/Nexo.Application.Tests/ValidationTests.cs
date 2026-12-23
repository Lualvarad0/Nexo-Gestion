using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Application.Catalog;
using Nexo.Application.Common;
using Nexo.Application.Identity;
using Nexo.Application.Platform;
using Nexo.Domain.Common;
using Nexo.Domain.Platform;

namespace Nexo.Application.Tests;

public sealed class ValidationDecoratorTests
{
    private sealed record Ping(string Name);

    private sealed class PingHandler : IHandler<Ping, string>
    {
        public int Calls { get; private set; }

        public Task<Result<string>> Handle(Ping request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<Result<string>>($"Hola {request.Name}");
        }
    }

    private sealed class PingValidator : AbstractValidator<Ping>
    {
        public PingValidator() => RuleFor(x => x.Name).NotEmpty().WithMessage("Escribe el nombre.");
    }

    [Fact]
    public async Task Invalid_request_never_reaches_handler_and_returns_details()
    {
        var inner = new PingHandler();
        var decorator = new ValidationDecorator<Ping, string>(inner, [new PingValidator()]);

        var failed = await decorator.Handle(new Ping(""), TestContext.Current.CancellationToken);
        Assert.True(failed.IsFailure);
        Assert.Equal("validation.failed", failed.Error!.Code);
        Assert.Equal(["Escribe el nombre."], failed.Error.Details!["name"]);
        Assert.Equal(0, inner.Calls);

        var ok = await decorator.Handle(new Ping("Ana"), TestContext.Current.CancellationToken);
        Assert.Equal("Hola Ana", ok.Value);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public void Application_handlers_are_registered_behind_the_decorator()
    {
        var services = new ServiceCollection().AddApplication();
        var descriptor = services.Single(d => d.ServiceType == typeof(IHandler<SaveProductCommand, ProductDto>));
        Assert.NotNull(descriptor.ImplementationFactory);
    }
}

public sealed class ValidatorTests
{
    [Fact]
    public void Product_validator_messages_are_spanish()
    {
        var result = new SaveProductValidator().Validate(new SaveProductCommand("", "", "", "", -1, 0, 0, false, -1));
        Assert.Contains(result.Errors, e => e.ErrorMessage == "El código es obligatorio.");
        Assert.Contains(result.Errors, e => e.ErrorMessage == "El costo no puede ser negativo.");
        Assert.Contains(result.Errors, e => e.ErrorMessage == "El precio con tarjeta debe ser mayor que cero.");
    }

    [Fact]
    public async Task Company_wizard_requires_operator_for_third_party_warehouse()
    {
        var ct = TestContext.Current.CancellationToken;
        var command = new CreateCompanyCommand("Agro", "Agro S.A.", "Ana", "ana@agro.ec", "Ecuador", InventoryMode.ThirdPartyWarehouse,
            null, null, null, "ws-agro", CompanyPlan.Professional);
        var validator = new CreateCompanyValidator(new FakeEmailDomains());
        var result = await validator.ValidateAsync(command, ct);
        Assert.Contains(result.Errors, e => e.ErrorMessage == "Registra la entidad que opera la bodega.");
        Assert.True((await validator.ValidateAsync(command with { OperatorName = "LogiPacífico S.A." }, ct)).IsValid);
    }

    [Theory]
    [InlineData("ana@agro.ec", true)]
    [InlineData("ana.maria+ventas@sub.agro.com.ec", true)]
    [InlineData("ana@agro", false)]
    [InlineData("ana..maria@agro.ec", false)]
    [InlineData("ana maria@agro.ec", false)]
    [InlineData("ana@-agro.ec", false)]
    [InlineData("ana@agro.c", false)]
    [InlineData("@agro.ec", false)]
    [InlineData("ana@agro.ec.", false)]
    public void Email_format_is_strict(string email, bool expected) => Assert.Equal(expected, EmailRules.IsWellFormed(email));

    [Fact]
    public async Task Owner_email_must_have_a_domain_that_receives_mail()
    {
        var ct = TestContext.Current.CancellationToken;
        var validator = new SendOwnerInvitationValidator(new FakeEmailDomains());
        var ok = new SendOwnerInvitationCommand("Ana", "ana@agro.ec", Nexo.Domain.Identity.CompanyRole.CompanyOwner, null);
        Assert.True((await validator.ValidateAsync(ok, ct)).IsValid);

        var missing = await validator.ValidateAsync(ok with { Email = "ana@no-existe.ec" }, ct);
        Assert.Contains(missing.Errors, e => e.ErrorMessage.Contains("no existe"));
        var noMx = await validator.ValidateAsync(ok with { Email = "ana@sin-correo.ec" }, ct);
        Assert.Contains(noMx.Errors, e => e.ErrorMessage.Contains("no recibe correos"));
        var malformed = await validator.ValidateAsync(ok with { Email = "ana@agro" }, ct);
        Assert.Contains(malformed.Errors, e => e.ErrorMessage == "El correo no tiene un formato válido.");
    }

    private sealed class FakeEmailDomains : IEmailDomainVerifier
    {
        public Task<EmailDomainStatus> CheckAsync(string email, CancellationToken cancellationToken) =>
            Task.FromResult(EmailRules.Domain(email) switch
            {
                "no-existe.ec" => EmailDomainStatus.DomainNotFound,
                "sin-correo.ec" => EmailDomainStatus.NoMailServer,
                _ => EmailDomainStatus.Valid,
            });
    }

    [Fact]
    public void Invitation_password_policy()
    {
        var validator = new AcceptInvitationValidator();
        var account = new NewAccount("Ana", "Vera", "09 9812 3456", true);
        AcceptInvitationCommand With(string password, NewAccount? data) => new("t", password, data);
        Assert.True(validator.Validate(With("Segura-2026x", account)).IsValid);
        Assert.False(validator.Validate(With("Segura-2026x", account with { Phone = "04 260 1234" })).IsValid);
        Assert.False(validator.Validate(With("Segura-2026x", account with { AcceptTerms = false })).IsValid);
        Assert.False(validator.Validate(With("Segura-2026x", account with { LastName = " " })).IsValid);
        // Quien ya tiene cuenta usa su contraseña actual, aunque sea anterior a la regla del símbolo.
        Assert.True(validator.Validate(With("Antigua2025", null)).IsValid);
    }

    [Theory]
    [InlineData("Corta-26", "10 caracteres")]
    [InlineData("todo-minuscula-1", "mayúscula")]
    [InlineData("TODO-MAYUSCULA-1", "minúscula")]
    [InlineData("Sin-Numeros-Aqui", "número")]
    [InlineData("SinSimbolo2026", "símbolo")]
    public void Each_password_rule_explains_what_is_missing(string password, string expected)
    {
        var result = new AcceptInvitationValidator().Validate(new AcceptInvitationCommand("t", password, new NewAccount("Ana", "Vera", "0998123456", true)));
        Assert.Contains(expected, Assert.Single(result.Errors).ErrorMessage);
    }
}
