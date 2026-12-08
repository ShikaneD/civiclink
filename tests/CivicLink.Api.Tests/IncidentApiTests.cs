using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CivicLink.Domain;

namespace CivicLink.Api.Tests;

public class IncidentApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "correct-horse-battery";
    private static readonly Guid Tshwane = KnownMunicipalities.Tshwane.Id;
    private static readonly Guid Johannesburg = KnownMunicipalities.Johannesburg.Id;

    private sealed record Tokens(string AccessToken, string RefreshToken, int ExpiresInSeconds);
    private sealed record TestUser(HttpClient Client, string Email, Guid Id);

    /// <summary>Random spot in Gauteng so tests sharing a database never see each other's incidents.</summary>
    private static (double lat, double lon) Spot() =>
        (-26.2 + Random.Shared.NextDouble() * 0.4, 27.9 + Random.Shared.NextDouble() * 0.6);

    private async Task<TestUser> NewUserAsync(Role role = Role.Resident, Guid? municipalityId = null)
    {
        var anonymous = factory.CreateClient();
        var email = $"user{Guid.NewGuid():N}@example.com";
        var register = await anonymous.PostAsJsonAsync("/api/auth/register",
            new { email, password = Password, displayName = "Test" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        if (role != Role.Resident) await factory.SetRoleAsync(email, role, municipalityId);

        var login = await anonymous.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var tokens = (await login.Content.ReadFromJsonAsync<Tokens>())!;
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", tokens.AccessToken);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        return new TestUser(client, email, Guid.Parse(me.GetProperty("id").GetString()!));
    }

    private static async Task<JsonElement> CreateAsync(HttpClient client, double lat, double lon,
        string category = "Roads", string municipality = "TSH")
    {
        var response = await client.PostAsJsonAsync("/api/incidents", new
        {
            municipalityCode = municipality, category, latitude = lat, longitude = lon, description = "Large pothole"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Guid IdOf(JsonElement incident) => incident.GetProperty("id").GetGuid();
    private static string Status(JsonElement incident) => incident.GetProperty("status").GetString()!;

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r) =>
        await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Create_RequiresAuthentication()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/incidents",
            new { municipalityCode = "TSH", category = "Roads", latitude = -25.7, longitude = 28.2, description = "x" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Create_ReturnsSubmittedIncident_NotAcknowledged()
    {
        var resident = await NewUserAsync();
        var (lat, lon) = Spot();

        var incident = await CreateAsync(resident.Client, lat, lon);

        Assert.Equal("Submitted", Status(incident));
        Assert.Equal("TSH", incident.GetProperty("municipalityCode").GetString());
        Assert.False(incident.GetProperty("isOfficiallyAcknowledged").GetBoolean());
        Assert.False(incident.GetProperty("isCommunityVerified").GetBoolean());
    }

    [Theory]
    [InlineData("XXX", "Roads", -25.7, 28.2)]       // unknown municipality
    [InlineData("TSH", "Spaceships", -25.7, 28.2)]  // unknown category
    [InlineData("TSH", "Roads", 51.5, -0.1)]        // outside South Africa
    public async Task Create_RejectsInvalidInput(string municipality, string category, double lat, double lon)
    {
        var resident = await NewUserAsync();
        var response = await resident.Client.PostAsJsonAsync("/api/incidents", new
        {
            municipalityCode = municipality, category, latitude = lat, longitude = lon, description = "x"
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_DoesNotExposePersonalData()
    {
        var reporter = await NewUserAsync();
        var viewer = await NewUserAsync();
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(reporter.Client, lat, lon));

        var response = await viewer.Client.GetAsync($"/api/incidents/{id}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(reporter.Email, body);
        Assert.DoesNotContain(reporter.Id.ToString(), body);
    }

        [Fact]
    public async Task Nearby_SuggestsExistingIncident_OfSameCategoryOnly()
    {
        var resident = await NewUserAsync();
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(resident.Client, lat, lon, "Roads"));
        var position = FormattableString.Invariant($"latitude={lat}&longitude={lon}");

        var sameCategory = await resident.Client.GetFromJsonAsync<JsonElement>(
            $"/api/incidents/nearby?municipalityCode=TSH&category=Roads&{position}");
        var otherCategory = await resident.Client.GetFromJsonAsync<JsonElement>(
            $"/api/incidents/nearby?municipalityCode=TSH&category=Water&{position}");

        Assert.Contains(sameCategory.EnumerateArray(), x => x.GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain(otherCategory.EnumerateArray(), x => x.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task Nearby_RejectsCoordinatesOutsideSouthAfrica()
    {
        var resident = await NewUserAsync();
        var response = await resident.Client.GetAsync(
            "/api/incidents/nearby?municipalityCode=TSH&category=Roads&latitude=-260123&longitude=27.95");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Verify_AuthorCannotVerifyOwn_AndThreeOthersMakeItCommunityVerified()
    {
        var author = await NewUserAsync();
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(author.Client, lat, lon));

        var own = await author.Client.PostAsync($"/api/incidents/{id}/verify", null);
        Assert.Equal(HttpStatusCode.Conflict, own.StatusCode);

        JsonElement last = default;
        for (var n = 0; n < 3; n++)
        {
            var neighbour = await NewUserAsync();
            var response = await neighbour.Client.PostAsync($"/api/incidents/{id}/verify", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            last = await BodyAsync(response);
        }

        Assert.True(last.GetProperty("isCommunityVerified").GetBoolean());
        Assert.Equal("Submitted", Status(last));
    }

    [Fact]
    public async Task Acknowledge_OnlyByMunicipalStaffOfTheSameMunicipality()
    {
        var resident = await NewUserAsync();
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(resident.Client, lat, lon));
        var otherCityOfficial = await NewUserAsync(Role.MunicipalOfficial, Johannesburg);
        var official = await NewUserAsync(Role.MunicipalOfficial, Tshwane);

        Assert.Equal(HttpStatusCode.Forbidden, (await resident.Client.PostAsync($"/api/incidents/{id}/acknowledge", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherCityOfficial.Client.PostAsync($"/api/incidents/{id}/acknowledge", null)).StatusCode);

        var ok = await official.Client.PostAsync($"/api/incidents/{id}/acknowledge", null);
        var view = await BodyAsync(ok);

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("Acknowledged", Status(view));
        Assert.True(view.GetProperty("isOfficiallyAcknowledged").GetBoolean());
    }

    [Fact]
    public async Task ResidentRecordedReference_IsNotAnAcknowledgement_AndDuplicatesAreIgnored()
    {
        var resident = await NewUserAsync();
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(resident.Client, lat, lon));

        var first = await resident.Client.PostAsJsonAsync($"/api/incidents/{id}/references",
            new { channel = "TshwaneApp", number = "SR-100200" });
        var again = await resident.Client.PostAsJsonAsync($"/api/incidents/{id}/references",
            new { channel = "TshwaneApp", number = "sr-100200" });
        var view = await BodyAsync(again);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(1, view.GetProperty("references").GetArrayLength());
        Assert.Equal("ResidentRecorded", view.GetProperty("references")[0].GetProperty("recordedBy").GetString());
        Assert.Equal("Submitted", Status(view));
        Assert.False(view.GetProperty("isOfficiallyAcknowledged").GetBoolean());
    }

    [Fact]
    public async Task Reference_RejectsBadInput()
    {
        var resident = await NewUserAsync();
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(resident.Client, lat, lon));

        var badNumber = await resident.Client.PostAsJsonAsync($"/api/incidents/{id}/references",
            new { channel = "TshwaneApp", number = "<script>" });
        var badChannel = await resident.Client.PostAsJsonAsync($"/api/incidents/{id}/references",
            new { channel = "Carrier pigeon", number = "SR-100200" });

        Assert.Equal(HttpStatusCode.BadRequest, badNumber.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badChannel.StatusCode);
    }

    [Fact]
    public async Task Assignment_RequiresAcknowledgement_AndOnlyTheAssignedWorkerCanStartWork()
    {
        var resident = await NewUserAsync();
        var official = await NewUserAsync(Role.MunicipalOfficial, Tshwane);
        var worker = await NewUserAsync(Role.FieldWorker, Tshwane);
        var otherWorker = await NewUserAsync(Role.FieldWorker, Tshwane);
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(resident.Client, lat, lon));
        var assign = new { departmentId = Guid.NewGuid(), fieldWorkerId = worker.Id };

        var tooEarly = await official.Client.PostAsJsonAsync($"/api/incidents/{id}/assign", assign);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);

        await official.Client.PostAsync($"/api/incidents/{id}/acknowledge", null);
        var assigned = await official.Client.PostAsJsonAsync($"/api/incidents/{id}/assign", assign);
        Assert.Equal("Assigned", Status(await BodyAsync(assigned)));

        Assert.Equal(HttpStatusCode.Forbidden, (await otherWorker.Client.PostAsync($"/api/incidents/{id}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.Client.PostAsync($"/api/incidents/{id}/start", null)).StatusCode);

        var started = await worker.Client.PostAsync($"/api/incidents/{id}/start", null);
        Assert.Equal("InProgress", Status(await BodyAsync(started)));
    }

    [Fact]
    public async Task Moderation_HidesIncidentFromResidents_ButNotModerators()
    {
        var resident = await NewUserAsync();
        var moderator = await NewUserAsync(Role.CommunityModerator);
        var (lat, lon) = Spot();
        var id = IdOf(await CreateAsync(resident.Client, lat, lon));

        var denied = await resident.Client.PostAsJsonAsync($"/api/incidents/{id}/moderation", new { hide = true, reason = "x" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var hidden = await moderator.Client.PostAsJsonAsync($"/api/incidents/{id}/moderation",
            new { hide = true, reason = "Contains personal data" });
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await resident.Client.GetAsync($"/api/incidents/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await moderator.Client.GetAsync($"/api/incidents/{id}")).StatusCode);

        await moderator.Client.PostAsJsonAsync($"/api/incidents/{id}/moderation", new { hide = false, reason = "Cleaned up" });
        Assert.Equal(HttpStatusCode.OK, (await resident.Client.GetAsync($"/api/incidents/{id}")).StatusCode);
    }

    [Fact]
    public async Task Merge_PreservesReports_AndLocksTheDuplicate()
    {
        var resident = await NewUserAsync();
        var moderator = await NewUserAsync(Role.CommunityModerator);
        var (lat, lon) = Spot();
        var primaryId = IdOf(await CreateAsync(resident.Client, lat, lon));
        var duplicateId = IdOf(await CreateAsync(resident.Client, lat + 0.0001, lon));

        var denied = await resident.Client.PostAsJsonAsync($"/api/incidents/{duplicateId}/merge", new { primaryId });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var merged = await moderator.Client.PostAsJsonAsync($"/api/incidents/{duplicateId}/merge", new { primaryId });
        var primary = await BodyAsync(merged);
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        Assert.Equal(2, primary.GetProperty("reports").GetArrayLength());

        var duplicate = await resident.Client.GetFromJsonAsync<JsonElement>($"/api/incidents/{duplicateId}");
        Assert.Equal(primaryId, duplicate.GetProperty("mergedIntoId").GetGuid());

        var neighbour = await NewUserAsync();
        var verify = await neighbour.Client.PostAsync($"/api/incidents/{duplicateId}/verify", null);
        Assert.Equal(HttpStatusCode.Conflict, verify.StatusCode);
    }
}
