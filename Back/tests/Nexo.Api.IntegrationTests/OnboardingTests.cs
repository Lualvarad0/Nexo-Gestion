using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ImageMagick;

namespace Nexo.Api.IntegrationTests;

/// <summary>Pasos que siguen a la creación de la cuenta.</summary>
public sealed class OnboardingTests(ActivationHost host) : IClassFixture<ActivationHost>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object Form(string taxId = "0992874563001", string receipt = "a4", string? logo = null, bool removeLogo = false, string name = "TecnoSur Prueba") => new
    {
        name, legalName = "TecnoSur Prueba S.A.S.", taxId, city = "Guayaquil", phone = "0998123456", address = "Av. 9 de Octubre 1203",
        activity = "MobileRepair", receiptFormat = receipt, logo, removeLogo,
    };

    private static string Picture(MagickFormat format, uint side = 900)
    {
        using var image = new MagickImage(MagickColors.SteelBlue, side, side);
        return "data:image/png;base64," + Convert.ToBase64String(image.ToByteArray(format));
    }

    [Fact]
    public async Task The_owner_reviews_the_company_and_the_receipt_size_becomes_the_default()
    {
        var (_, _, owner, _) = await host.ActivateOwnerAsync();
        using var session = owner;
        var before = await owner.GetFromJsonAsync<JsonElement>("/api/v1/onboarding/company", Ct);
        Assert.False(string.IsNullOrEmpty(before.GetProperty("name").GetString()));
        Assert.Equal("a5", before.GetProperty("receiptFormat").GetString());

        var saved = await owner.PutAsJsonAsync("/api/v1/onboarding/company", Form(logo: Picture(MagickFormat.Png)), Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        var after = await owner.GetFromJsonAsync<JsonElement>("/api/v1/onboarding/company", Ct);
        Assert.Equal("TecnoSur Prueba", after.GetProperty("name").GetString());
        Assert.Equal("MobileRepair", after.GetProperty("activity").GetString());
        Assert.StartsWith("data:image/jpeg", after.GetProperty("logo").GetString());
        Assert.Equal("a4", (await owner.GetFromJsonAsync<JsonElement>("/api/v1/settings/documents", Ct)).GetProperty("receiptFormat").GetString());

        Assert.True((await owner.PutAsJsonAsync("/api/v1/onboarding/company", Form(removeLogo: true), Ct)).IsSuccessStatusCode);
        Assert.Equal(JsonValueKind.Null, (await owner.GetFromJsonAsync<JsonElement>("/api/v1/onboarding/company", Ct)).GetProperty("logo").ValueKind);
    }

    [Theory]
    [InlineData("099287456300", "taxId")]    // 12 dígitos
    [InlineData("9992874563001", "taxId")]   // provincia inexistente
    [InlineData("0992874563000", "taxId")]   // establecimiento 000
    [InlineData("0912345678", "taxId")]      // una cédula no es un RUC
    public async Task An_invalid_ruc_is_rejected(string taxId, string field)
    {
        var (_, _, owner, _) = await host.ActivateOwnerAsync();
        using var session = owner;
        var response = await owner.PutAsJsonAsync("/api/v1/onboarding/company", Form(taxId), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Only_png_and_jpg_logos_up_to_two_megabytes_are_accepted()
    {
        var (_, _, owner, _) = await host.ActivateOwnerAsync();
        using var session = owner;
        var tooBig = "data:image/png;base64," + Convert.ToBase64String(new byte[2 * 1024 * 1024 + 10]);
        foreach (var logo in new[] { Picture(MagickFormat.WebP), tooBig, "data:image/png;base64,bm8gZXMgdW5hIGltYWdlbg==" })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync("/api/v1/onboarding/company", Form(logo: logo), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync("/api/v1/onboarding/company", Form(receipt: "carta"), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_team_member_cannot_see_or_change_the_company_step()
    {
        var (_, _, owner, _) = await host.ActivateOwnerAsync();
        using var ownerSession = owner;
        using var member = await host.ActivateMemberAsync(owner);
        var context = await member.GetFromJsonAsync<JsonElement>("/api/v1/onboarding", Ct);
        Assert.False(context.GetProperty("isOwner").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/onboarding/company", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PutAsJsonAsync("/api/v1/onboarding/company", Form(), Ct)).StatusCode);
    }
}
