using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Nexo.Api.IntegrationTests;

public sealed class TeamTests(NexoApiFactory factory) : IClassFixture<NexoApiFactory>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static async Task<JsonElement> MemberAsync(HttpClient client, string name) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/v1/team/members", Ct)).EnumerateArray().First(m => m.GetProperty("fullName").GetString() == name);

    [Fact]
    public async Task Owner_sees_members_teams_and_the_role_matrix()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var marco = await MemberAsync(owner, "Marco Vélez");
        Assert.Equal("Luis Chiriboga", marco.GetProperty("supervisor").GetString());
        Assert.Contains(marco.GetProperty("teams").EnumerateArray(), t => t.GetProperty("name").GetString() == "Servicio técnico");

        var teams = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/teams", Ct);
        Assert.Contains(teams.EnumerateArray(), t => t.GetProperty("name").GetString() == "Campo");
        var roles = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/roles", Ct);
        var technician = roles.EnumerateArray().First(r => r.GetProperty("role").GetString() == "Technician");
        Assert.Equal("None", technician.GetProperty("modules").GetProperty("Sales").GetString());
        var summary = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/summary", Ct);
        Assert.True(summary.GetProperty("active").GetInt32() >= 10);
    }

    [Fact]
    public async Task Invited_member_accepts_and_gets_the_assigned_role()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", Ct);
        var daule = options.GetProperty("branches").EnumerateArray().First(b => b.GetProperty("name").GetString() == "Sucursal Daule").GetProperty("id").GetGuid();
        var email = $"nuevo-{Guid.NewGuid():N}@ejemplo.test";

        var invalid = await owner.PostAsJsonAsync("/api/v1/team/invitations", new { emails = new[] { "no-es-correo" }, role = "FieldStaff", branchIds = new[] { daule } }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var asOwner = await owner.PostAsJsonAsync("/api/v1/team/invitations", new { emails = new[] { email }, role = "CompanyOwner", branchIds = new[] { daule } }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, asOwner.StatusCode);

        var sent = await owner.PostAsJsonAsync("/api/v1/team/invitations", new
        {
            emails = new[] { email, "kjaramillo@tecnosur.ec" }, role = "FieldStaff", branchIds = new[] { daule }, message = "Bienvenido al equipo de campo.",
        }, Ct);
        sent.EnsureSuccessStatusCode();
        var result = await sent.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Single(result.GetProperty("sent").EnumerateArray());
        Assert.Contains("ya es parte del equipo", result.GetProperty("skipped")[0].GetString());

        var list = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/invitations", Ct);
        var invitation = list.EnumerateArray().First(i => i.GetProperty("email").GetString() == email);
        Assert.Equal("Pending", invitation.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/v1/team/invitations/{invitation.GetProperty("id").GetGuid()}/resend", null, Ct)).StatusCode);
        list = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/invitations", Ct);
        Assert.Equal(2, list.EnumerateArray().Count(i => i.GetProperty("email").GetString() == email));
        Assert.Single(list.EnumerateArray(), i => i.GetProperty("email").GetString() == email && i.GetProperty("status").GetString() == "Pending");
    }

    [Fact]
    public async Task Role_changes_and_deactivation_follow_the_rules()
    {
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var luis = (await MemberAsync(owner, "Luis Chiriboga")).GetProperty("userId").GetGuid();
        var me = (await MemberAsync(owner, "Hernán Mendoza")).GetProperty("userId").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync($"/api/v1/team/members/{me}/role", new { role = "Sales" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync($"/api/v1/team/members/{luis}/role", new { role = "CompanyOwner" }, Ct)).StatusCode);

        var (luisClient, _) = await factory.LoginAsync("lchiriboga@tecnosur.ec");
        var (sales, _) = await factory.LoginAsync("kjaramillo@tecnosur.ec");
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.GetAsync("/api/v1/team/members", Ct)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync($"/api/v1/team/members/{luis}/status", new { active = false }, Ct)).StatusCode);
        // Al desactivarlo se cierran sus sesiones en la empresa.
        Assert.Equal(HttpStatusCode.Unauthorized, (await luisClient.GetAsync("/api/v1/auth/session", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync($"/api/v1/team/members/{luis}/status", new { active = true }, Ct)).StatusCode);
        Assert.Equal("Active", (await MemberAsync(owner, "Luis Chiriboga")).GetProperty("status").GetString());

        // Un supervisor puede ver el equipo pero no cambiar roles.
        var (supervisor, _) = await factory.LoginAsync("dtorres@tecnosur.ec");
        Assert.Equal(HttpStatusCode.OK, (await supervisor.GetAsync("/api/v1/team/members", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.PutAsJsonAsync($"/api/v1/team/members/{luis}/role", new { role = "Sales" }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Company_quota_reserves_pending_invites_and_releases_revoked_ones()
    {
        var (owner, auth) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        var company = auth.Session.Workspace!.Id;
        var quotaPath = $"/api/v1/platform/companies/{company}/team/invitation-quota";
        var options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", Ct);
        var branch = options.GetProperty("branches")[0].GetProperty("id").GetGuid();
        var quota = options.GetProperty("quota");
        var used = quota.GetProperty("activeUsers").GetInt32() + quota.GetProperty("pendingInvitations").GetInt32();
        var email = $"cupo-{Guid.NewGuid():N}@ejemplo.test";
        object Invite(string address) => new { emails = new[] { address }, role = "FieldStaff", branchIds = new[] { branch } };

        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync(quotaPath, new { limit = used + 1 }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(quotaPath, new { limit = used - 1 }, Ct)).StatusCode);
        (await admin.PutAsJsonAsync(quotaPath, new { limit = used + 1 }, Ct)).EnsureSuccessStatusCode();
        try
        {
            (await owner.PostAsJsonAsync("/api/v1/team/invitations", Invite(email), Ct)).EnsureSuccessStatusCode();
            // Pasado el cupo quedan los dos de la gracia; tres más no caben.
            Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/v1/team/invitations", new
            {
                emails = Enumerable.Range(0, 3).Select(_ => $"otro-{Guid.NewGuid():N}@ejemplo.test"), role = "FieldStaff", branchIds = new[] { branch },
            }, Ct)).StatusCode);
            var rows = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/invitations", Ct);
            var invitation = rows.EnumerateArray().Single(i => i.GetProperty("email").GetString() == email).GetProperty("id").GetGuid();
            (await owner.PostAsync($"/api/v1/team/invitations/{invitation}/resend", null, Ct)).EnsureSuccessStatusCode();
            rows = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/invitations", Ct);
            var pending = rows.EnumerateArray().Single(i => i.GetProperty("email").GetString() == email &&
                i.GetProperty("status").GetString() == "Pending").GetProperty("id").GetGuid();
            (await owner.PostAsync($"/api/v1/team/invitations/{pending}/revoke", null, Ct)).EnsureSuccessStatusCode();
            options = await owner.GetFromJsonAsync<JsonElement>("/api/v1/team/options", Ct);
            Assert.Equal(3, options.GetProperty("quota").GetProperty("remaining").GetInt32());
        }
        finally
        {
            (await admin.PutAsJsonAsync(quotaPath, new { limit = (int?)null }, Ct)).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Permission_exceptions_apply_to_the_member_and_the_api()
    {
        var (technical, auth) = await factory.LoginAsync("mvelez@tecnosur.ec");
        var (platform, _) = await factory.LoginAsync("andres@nexogestion.app");
        var company = auth.Session.Workspace!.Id;
        var path = $"/api/v1/platform/companies/{company}/team/{auth.Session.User.Id}/permissions";
        const string inventory = "/api/v1/inventory/stock/summary";
        const string service = "/api/v1/service/summary";
        Assert.Equal(HttpStatusCode.Forbidden, (await technical.GetAsync(inventory, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await technical.PutAsJsonAsync(path, new
        {
            exceptions = new Dictionary<string, bool> { ["Inventory.View"] = true }, reason = "Prueba de permisos",
        }, Ct)).StatusCode);
        try
        {
            (await platform.PutAsJsonAsync(path, new
            {
                exceptions = new Dictionary<string, bool> { ["Inventory.View"] = true, ["Service.View"] = false },
                reason = "Verificar excepciones operativas",
            }, Ct)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.Unauthorized, (await technical.GetAsync(inventory, Ct)).StatusCode);
            var (updated, changed) = await factory.LoginAsync("mvelez@tecnosur.ec");
            Assert.Contains("Inventory.View", changed.Session.Permissions);
            Assert.DoesNotContain("Service.Create", changed.Session.Permissions);
            (await updated.GetAsync(inventory, Ct)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.Forbidden, (await updated.GetAsync(service, Ct)).StatusCode);
        }
        finally
        {
            (await platform.PutAsJsonAsync(path, new
            {
                exceptions = new Dictionary<string, bool>(), reason = "Limpiar los permisos de prueba",
            }, Ct)).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Platform_can_manage_company_modules_without_losing_core_access()
    {
        var (owner, auth) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var (admin, _) = await factory.LoginAsync("andres@nexogestion.app");
        var company = auth.Session.Workspace!.Id;
        var team = $"/api/v1/platform/companies/{company}/team";
        var data = await admin.GetFromJsonAsync<JsonElement>(team, Ct);
        var previous = data.GetProperty("modules").EnumerateArray().Where(m => m.GetProperty("enabled").GetBoolean())
            .Select(m => m.GetProperty("module").GetString()!).ToArray();
        var reduced = previous.Where(m => m != "Service" && m != "Home").ToArray();
        object Change(string[] next, string[] expected) => new { enabled = next, previous = expected, reason = "Verificar control de módulos" };
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync(team + "/modules", Change(reduced, previous), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(team + "/modules",
            Change(previous.Where(m => m != "Inventory").ToArray(), previous), Ct)).StatusCode);
        (await admin.PutAsJsonAsync(team + "/modules", Change(reduced, previous), Ct)).EnsureSuccessStatusCode();
        var effective = reduced.Append("Home").ToArray();
        try
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync("/api/v1/service/summary", Ct)).StatusCode);
            var (fresh, session) = await factory.LoginAsync("hmendoza@tecnosur.ec");
            Assert.Contains("Home.View", session.Session.Permissions);
            Assert.DoesNotContain("Service.View", session.Session.Permissions);
            Assert.Equal(HttpStatusCode.Forbidden, (await fresh.GetAsync("/api/v1/service/summary", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(team + "/modules", Change(previous, previous), Ct)).StatusCode);
        }
        finally
        {
            (await admin.PutAsJsonAsync(team + "/modules", Change(previous, effective), Ct)).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task Platform_can_classify_archive_and_restore_a_company()
    {
        var (platform, _) = await factory.LoginAsync("andres@nexogestion.app");
        var slug = $"ws-archivo-{Guid.NewGuid():N}";
        using var created = await platform.PostAsJsonAsync("/api/v1/platform/companies", new
        {
            name = "Taller temporal", legalName = "Taller temporal", contactName = "Contacto de prueba",
            contactEmail = "taller@ejemplo.test", country = "Ecuador", inventoryMode = "OwnLocations",
            slug, plan = "Professional", activity = "MobileRepair",
        }, Ct);
        created.EnsureSuccessStatusCode();
        var company = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var url = $"/api/v1/platform/companies/{company}";
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        object Change(bool archived, string confirmation) => new { archived, reason = "Prueba de archivo reversible", confirmation };
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync(url + "/team/archive", Change(true, slug), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await platform.PutAsJsonAsync(url + "/team/archive", Change(true, "incorrecto"), Ct)).StatusCode);
        (await platform.PutAsJsonAsync(url + "/team/archive", Change(true, slug), Ct)).EnsureSuccessStatusCode();
        var archived = await platform.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Equal("Archived", archived.GetProperty("status").GetString());
        Assert.Equal("MobileRepair", archived.GetProperty("activity").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await platform.PostAsync(url + "/activate", null, Ct)).StatusCode);
        (await platform.PutAsJsonAsync(url + "/team/archive", Change(false, ""), Ct)).EnsureSuccessStatusCode();
        Assert.Equal("Suspended", (await platform.GetFromJsonAsync<JsonElement>(url, Ct)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Company_invitation_history_counts_unique_recipients_by_inviter_and_tracks_plan_changes()
    {
        var (platform, _) = await factory.LoginAsync("andres@nexogestion.app");
        var (owner, _) = await factory.LoginAsync("hmendoza@tecnosur.ec");
        var company = new
        {
            name = "Prueba de planes", legalName = "Prueba de planes", contactName = "Cuenta de prueba",
            contactEmail = "planes@ejemplo.test", country = "Ecuador", inventoryMode = "OwnLocations",
            slug = $"ws-plan-{Guid.NewGuid():N}", plan = "Basic", activity = "Other",
        };
        using var created = await platform.PostAsJsonAsync("/api/v1/platform/companies", company, Ct);
        created.EnsureSuccessStatusCode();
        var initial = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var url = $"/api/v1/platform/companies/{initial.GetProperty("id").GetGuid()}";
        var firstAssigned = initial.GetProperty("planAssignedAt").GetDateTimeOffset();
        var source = url + "/team/invitations";
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(source, Ct)).StatusCode);
        var invitation = new { fullName = company.contactName, email = company.contactEmail, role = "CompanyOwner" };
        (await platform.PostAsJsonAsync(url + "/owner-invitation", invitation, Ct)).EnsureSuccessStatusCode();
        (await platform.PostAsJsonAsync(url + "/owner-invitation", invitation, Ct)).EnsureSuccessStatusCode();
        var groups = await platform.GetFromJsonAsync<JsonElement>(source, Ct);
        var group = Assert.Single(groups.EnumerateArray());
        Assert.Equal(1, group.GetProperty("peopleCount").GetInt32());
        Assert.Equal(2, group.GetProperty("invitations").GetArrayLength());

        using var unchanged = await platform.PutAsJsonAsync(url, new { company.name, company.legalName, company.contactEmail, company.country, company.activity }, Ct);
        unchanged.EnsureSuccessStatusCode();
        Assert.Equal(firstAssigned, (await unchanged.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("planAssignedAt").GetDateTimeOffset());
        using var changed = await platform.PutAsJsonAsync(url + "/subscription", new { plan = "Enterprise", payment = "Trial", reason = "Quiere probarlo" }, Ct);
        changed.EnsureSuccessStatusCode();
        var current = await changed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("Enterprise", current.GetProperty("plan").GetString());
        Assert.True(current.GetProperty("planAssignedAt").GetDateTimeOffset() > firstAssigned);
    }

    [Fact]
    public async Task Platform_password_recovery_lists_eligible_accounts_and_revokes_sessions()
    {
        const string account = "mvelez@tecnosur.ec";
        var (technician, auth) = await factory.LoginAsync(account);
        var (platform, _) = await factory.LoginAsync("andres@nexogestion.app");
        var team = $"/api/v1/platform/companies/{auth.Session.Workspace!.Id}/team";
        var endpoint = team + $"/{auth.Session.User.Id}/password";
        Assert.Equal(HttpStatusCode.Forbidden, (await technician.GetAsync(team + "/password-accounts", Ct)).StatusCode);
        var accounts = await platform.GetFromJsonAsync<JsonElement>(team + "/password-accounts", Ct);
        Assert.Contains(accounts.EnumerateArray(), item => item.GetProperty("email").GetString() == account);
        var password = $"Nexo!{Guid.NewGuid():N}9";
        object Input(string value) => new { password = value, reason = "Prueba aislada de recuperación" };
        try
        {
            (await platform.PutAsJsonAsync(endpoint, Input(password), Ct)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.Unauthorized, (await technician.GetAsync("/api/v1/auth/session", Ct)).StatusCode);
            using var client = factory.MobileClient();
            (await client.PostAsJsonAsync("/api/v1/auth/login", new { email = account, password }, Ct)).EnsureSuccessStatusCode();
        }
        finally
        {
            (await platform.PutAsJsonAsync(endpoint, Input(NexoApiFactory.SeedPassword), Ct)).EnsureSuccessStatusCode();
        }
    }
}
