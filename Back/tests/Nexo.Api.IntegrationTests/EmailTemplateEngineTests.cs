using Nexo.Application.Common;
using Nexo.Application.Emails;
using Nexo.Domain.Platform;
using Nexo.Infrastructure.Services;

namespace Nexo.Api.IntegrationTests;

public class EmailTemplateEngineTests
{
    private static readonly EmailTemplateDefinition Invitation = EmailTemplates.Find(EmailTemplates.Invitation)!;

    private static Dictionary<string, string?> Values(string? name = "Hernán", string company = "TecnoSur") => new()
    {
        ["nombre"] = name, ["empresa"] = company, ["correo"] = "h@x.ec", ["rol"] = "Propietario", ["plan"] = "Básico", ["vence"] = "30 de diciembre, 23:59",
        ["invita"] = "Cornerstone Develop",
    };

    private static EmailMessage Compose(EmailTemplateContent content, Dictionary<string, string?> values, bool highlight = false) =>
        EmailTemplateEngine.Compose(Invitation, content, new(Invitation.Key, "h@x.ec", values, "https://nexo.test/activar/abc"), highlight);

    [Fact]
    public void Every_original_text_is_valid_and_leaves_no_variable_unfilled()
    {
        Assert.Equal(12, EmailTemplates.All.Count);
        foreach (var t in EmailTemplates.All)
        {
            Assert.DoesNotContain(EmailTemplateEngine.Check(t, t.Original, Values()), i => i.Level != TemplateIssue.Ok);
            var values = t.Variables.ToDictionary(v => v, v => (string?)$"<{v}>");
            var message = EmailTemplateEngine.Compose(t, t.Original, new(t.Key, "h@x.ec", values, "https://nexo.test/x"));
            Assert.DoesNotContain("{{", EmailTemplate.Html(message) + EmailTemplate.Text(message) + message.Subject);
        }
    }

    [Fact]
    public void Data_and_template_text_are_escaped_and_data_is_never_read_as_template()
    {
        const string evil = "<script>alert(1)</script>{{correo}}\"\r\nBcc: otro@x.ec";
        var content = Invitation.Original with { Title = "<b>Hola</b> {{empresa}}", Subject = "{{empresa}}", Details = ["empresa"], Footer = "<img src=x onerror=alert(1)>" };
        foreach (var highlight in new[] { false, true })
        {
            var message = Compose(content, Values(evil, evil), highlight);
            var html = EmailTemplate.Html(message);
            Assert.DoesNotContain("<script", html);
            Assert.DoesNotContain("<b>", html);
            Assert.DoesNotContain("<img", html);
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;{{correo}}", html);
            Assert.DoesNotContain('\n', message.Subject);
            Assert.Equal(highlight, html.Contains("<mark", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Data_cannot_forge_the_highlight_marks() =>
        Assert.DoesNotContain("<mark", EmailTemplate.Html(Compose(Invitation.Original, Values(company: $"{EmailTemplateEngine.Mark}X{EmailTemplateEngine.EndMark}"))));

    [Theory]
    [InlineData("Hola {{nombre}}, entra", "Hola, entra")]
    [InlineData("{{nombre}}, tu cuenta te espera", "Tu cuenta te espera")]
    [InlineData("¡Bienvenido, {{nombre}}!", "¡Bienvenido!")]
    public void Without_a_name_the_greeting_still_reads_well(string text, string expected) =>
        Assert.Equal(expected, Compose(Invitation.Original with { Title = text }, Values(null)).Heading);

    [Theory]
    [InlineData("Hola {{apellido}}", "body")]
    [InlineData("Hola {{nombre}", "body")]
    [InlineData("Hola {{motivo}}", "body")]
    public void Unknown_or_broken_variables_are_errors(string body, string field)
    {
        var issue = Assert.Single(EmailTemplateEngine.Check(Invitation, Invitation.Original with { Body = body }, Values()), i => i.Level == TemplateIssue.Error);
        Assert.Equal(field, issue.Field);
    }

    [Fact]
    public void Subject_length_counts_the_filled_text_and_only_warns()
    {
        var issues = EmailTemplateEngine.Check(Invitation, Invitation.Original with { Subject = "{{empresa}} " + new string('x', 52) }, Values());
        Assert.Contains(issues, i => i is { Level: TemplateIssue.Warning, Field: "subject" });
        Assert.Contains("61 caracteres", issues[0].Text);
        Assert.DoesNotContain(issues, i => i.Level == TemplateIssue.Error);
        Assert.Contains(EmailTemplateEngine.Check(Invitation, Invitation.Original with { Button = " " }, Values()), i => i is { Level: TemplateIssue.Error, Field: "button" });
    }
}
