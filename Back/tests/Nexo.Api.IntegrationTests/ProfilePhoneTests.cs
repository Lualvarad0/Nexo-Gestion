using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Api.Identity;

namespace Nexo.Api.IntegrationTests;

public sealed class ProfilePhoneTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    [Fact]
    public async Task Phone_changes_only_after_matching_code_and_expired_codes_do_not_work()
    {
        var ct = TestContext.Current.CancellationToken;
        var sender = new CapturedSender();
        var clock = new ProfileClock();
        using var alternate = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IProfilePhoneSender>(sender);
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var client = alternate.CreateClient();
        client.DefaultRequestHeaders.Add("X-Client-Type", "mobile");
        var response = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email = "mvelez@tecnosur.ec", password = NexoApiFactory.SeedPassword }, ct);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(NexoApiFactory.Json, ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var before = await client.GetFromJsonAsync<JsonElement>("/api/v1/profile", ct);

        async Task<HttpResponseMessage> Start(string phone) =>
            await client.PostAsJsonAsync("/api/perfil/telefono", new { telefono = phone }, ct);

        async Task<HttpResponseMessage> Verify(string code) =>
            await client.PostAsJsonAsync("/api/perfil/telefono/verificar", new { codigo = code }, ct);

        using var invalid = await Start("80 000 0000");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        (await Start("99 000 0000")).EnsureSuccessStatusCode();
        Assert.Equal("+593990000000", sender.Phone);
        var pending = await client.GetFromJsonAsync<JsonElement>("/api/v1/profile", ct);
        Assert.Equal(before.GetProperty("phone").GetString(), pending.GetProperty("phone").GetString());

        var wrongCode = sender.Code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
        {
            using var wrong = await Verify(wrongCode);
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }
        using var depleted = await Verify(sender.Code!);
        Assert.Equal(HttpStatusCode.BadRequest, depleted.StatusCode);

        clock.Advance(TimeSpan.FromMinutes(2));
        (await Start("99 000 0000")).EnsureSuccessStatusCode();
        (await Verify(sender.Code!)).EnsureSuccessStatusCode();
        var updated = await client.GetFromJsonAsync<JsonElement>("/api/v1/profile", ct);
        Assert.Equal("+593990000000", updated.GetProperty("phone").GetString());
        Assert.True(updated.GetProperty("whatsAppVerified").GetBoolean());

        (await Start("99 000 0001")).EnsureSuccessStatusCode();
        clock.Advance(TimeSpan.FromMinutes(11));
        using var expired = await Verify(sender.Code!);
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
    }

    private sealed class ProfileClock : TimeProvider
    {
        private TimeSpan _offset;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + _offset;
        public void Advance(TimeSpan offset) => _offset += offset;
    }

    private sealed class CapturedSender : IProfilePhoneSender
    {
        public bool Enabled => true;
        public string? Phone { get; private set; }
        public string? Code { get; private set; }

        public Task<bool> Send(string phone, string code, CancellationToken ct)
        {
            Phone = phone;
            Code = code;
            return Task.FromResult(true);
        }
    }
}
