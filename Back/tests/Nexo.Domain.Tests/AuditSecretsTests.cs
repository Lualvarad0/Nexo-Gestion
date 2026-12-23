using Nexo.Domain.Common;

namespace Nexo.Domain.Tests;

public sealed class AuditSecretsTests
{
    [Theory]
    [InlineData("Contraseña temporal: Nx-7781-abC enviada", "Nx-7781-abC")]
    [InlineData("password=Secreta123", "Secreta123")]
    [InlineData("La clave es Lobo2026", "Lobo2026")]
    [InlineData("Authorization: Bearer abc.def-123", "abc.def-123")]
    [InlineData("usó eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl", "eyJhbGciOiJIUzI1NiJ9")]
    [InlineData("llave AKIAIOSFODNN7EXAMPLE", "AKIAIOSFODNN7EXAMPLE")]
    [InlineData("huella 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08", "9f86d081884c7d65")]
    public void Free_text_never_keeps_a_secret(string text, string secret)
    {
        var log = AuditLog.Create(AuditScope.Platform, AuditCategory.Security, null, DateTimeOffset.UnixEpoch, null, "Sistema", "x", text,
            detail: new AuditDetail { Reason = text, Object = text, Changes = [new("Nota", text, text)] });
        Assert.DoesNotContain(secret, log.Description + log.Reason + log.ObjectName + log.Changes);
    }

    [Theory]
    [InlineData("PasswordHash")]
    [InlineData("Contraseña")]
    [InlineData("SmtpPassword")]
    [InlineData("Token de acceso")]
    [InlineData("ApiKey")]
    [InlineData("Clave del equipo")]
    public void Secret_fields_are_masked_before_and_after(string field)
    {
        var masked = AuditSecrets.Mask(new AuditChange(field, "abc", null));
        Assert.Equal(new AuditChange(field, AuditSecrets.Hidden, null), masked);
    }

    [Fact]
    public void Ordinary_text_is_kept()
    {
        const string text = "Cambió el plan de Inicial a Profesional en 0192f0c4-7a4e-7a55-9d7c-0c6a5a5e2b11 · Motivo: pidió más usuarios";
        Assert.Equal(text, AuditSecrets.Mask(text));
        Assert.Equal(new AuditChange("Plan", "Inicial", "Profesional"), AuditSecrets.Mask(new AuditChange("Plan", "Inicial", "Profesional")));
    }
}
