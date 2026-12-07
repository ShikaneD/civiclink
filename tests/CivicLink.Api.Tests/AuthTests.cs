using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace CivicLink.Api.Tests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string GoodPassword = "correct-horse-battery";
    private sealed record Tokens(string AccessToken, string RefreshToken, int ExpiresInSeconds);

    private static string NewEmail() => $"user{Guid.NewGuid():N}@example.com";

    private async Task<(HttpClient client, string email, Tokens tokens)> RegisterAsync()
    {
        var client = factory.CreateClient();
        var email = NewEmail();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email, password = GoodPassword, displayName = "Test User" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var tokens = await response.Content.ReadFromJsonAsync<Tokens>();
        return (client, email, tokens!);
    }

    [Fact]
    public async Task Register_ReturnsTokens_AndMeShowsResident()
    {
        var (client, email, tokens) = await RegisterAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        var me = await client.GetFromJsonAsync<Dictionary<string, string?>>("/api/me");

        Assert.Equal(email, me!["email"]);
        Assert.Equal("Resident", me["role"]);
        Assert.Null(me["municipalityId"]);
    }

    [Fact]
    public async Task Register_CannotChooseOwnRole()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = NewEmail(), password = GoodPassword, displayName = "Sneaky", role = "PlatformAdministrator"
        });
        var tokens = (await response.Content.ReadFromJsonAsync<Tokens>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        var me = await client.GetFromJsonAsync<Dictionary<string, string?>>("/api/me");

        Assert.Equal("Resident", me!["role"]);
    }

    [Fact]
    public async Task Register_RejectsWeakPassword()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register",
            new { email = NewEmail(), password = "short", displayName = "X" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_RejectsDuplicateEmail()
    {
        var (client, email, _) = await RegisterAsync();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email, password = GoodPassword, displayName = "Again" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Me_RequiresAuthentication()
    {
        var response = await factory.CreateClient().GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_SucceedsWithCorrectPassword_AndFailsWithWrongOne()
    {
        var (client, email, _) = await RegisterAsync();

        var ok = await client.PostAsJsonAsync("/api/auth/login", new { email, password = GoodPassword });
        var bad = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "wrong-password-123" });

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
    }

    [Fact]
    public async Task Login_LocksAccountAfterRepeatedFailures()
    {
        var (client, email, _) = await RegisterAsync();
        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/auth/login", new { email, password = "wrong-password-123" });

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = GoodPassword });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_Rotates_AndReusingOldTokenRevokesTheFamily()
    {
        var (client, _, first) = await RegisterAsync();

        var rotated = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var second = (await rotated.Content.ReadFromJsonAsync<Tokens>())!;
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);

        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = first.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        var afterTheft = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = second.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterTheft.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        var (client, _, tokens) = await RegisterAsync();

        var logout = await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = tokens.RefreshToken });
        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Refresh_RejectsGarbageToken()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "not-a-token" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
