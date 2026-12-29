using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MedCore.IntegrationTests;

public class AuthTests(MedCoreApiFactory factory) : IClassFixture<MedCoreApiFactory>
{
    [Fact]
    public async Task Login_returns_an_access_token_and_the_profile_with_permissions()
    {
        var api = await ApiClient.LoginAsync(factory, "doctor1.sunrise@medcore.local");

        Assert.False(string.IsNullOrWhiteSpace(api.Token));
        Assert.Equal("Doctor", api.User!.Role);
        Assert.NotNull(api.User.HospitalId);
    }

    [Fact]
    public async Task Wrong_password_is_rejected_without_revealing_whether_the_account_exists()
    {
        var http = factory.CreateClient();
        var wrongPassword = await http.PostAsJsonAsync("/api/auth/login",
            new { email = "doctor1.sunrise@medcore.local", password = "not-the-password" });
        var unknownAccount = await http.PostAsJsonAsync("/api/auth/login",
            new { email = "nobody@nowhere.local", password = "not-the-password" });

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownAccount.StatusCode);
        Assert.Equal("INVALID_CREDENTIALS", RawApi.ErrorCode(await wrongPassword.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Me_requires_a_token()
    {
        var http = factory.CreateClient();
        var anonymous = await http.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var api = await ApiClient.LoginAsync(factory, "admin@sunrise.medcore.local");
        var me = await api.GetAsync<JsonElement>("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.Status);
        Assert.Equal("admin@sunrise.medcore.local", me.Body!.Data.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_a_replayed_token_revokes_the_session()
    {
        var api = await ApiClient.LoginAsync(factory, "reception.sunrise@medcore.local");
        var firstRefresh = api.RefreshToken!;

        var http = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });
        var rotated = await http.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = firstRefresh });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);

        var rotatedBody = JsonDocument.Parse(await rotated.Content.ReadAsStringAsync());
        var secondRefresh = rotatedBody.RootElement.GetProperty("data").GetProperty("refreshToken").GetString();
        Assert.NotNull(secondRefresh);
        Assert.NotEqual(firstRefresh, secondRefresh);

        // Replaying the token that was already rotated must fail and kill the family.
        var replay = await http.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = firstRefresh });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("REFRESH_TOKEN_REUSED", RawApi.ErrorCode(await replay.Content.ReadAsStringAsync()));

        var afterRevocation = await http.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = secondRefresh });
        Assert.Equal(HttpStatusCode.Unauthorized, afterRevocation.StatusCode);
    }

    [Fact]
    public async Task Registration_creates_a_patient_account_and_writes_a_verification_email_to_the_outbox()
    {
        var http = factory.CreateClient();
        var email = $"new.patient.{Guid.NewGuid():N}@example.com";
        var registered = await http.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = "Str0ngPassword!",
            firstName = "New",
            lastName = "Patient"
        });

        Assert.True(registered.StatusCode == HttpStatusCode.Created, await registered.Content.ReadAsStringAsync());

        var login = await http.PostAsJsonAsync("/api/auth/login", new { email, password = "Str0ngPassword!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var outbox = Directory.GetFiles(Path.Combine(Path.GetTempPath(), "medcore-tests"), "*.json", SearchOption.AllDirectories);
        Assert.NotEmpty(outbox);
    }

    [Fact]
    public async Task Duplicate_registration_is_rejected()
    {
        var http = factory.CreateClient();
        var email = $"duplicate.{Guid.NewGuid():N}@example.com";
        var body = new { email, password = "Str0ngPassword!", firstName = "Dupe", lastName = "Patient" };

        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/auth/register", body)).StatusCode);
        var second = await http.PostAsJsonAsync("/api/auth/register", body);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("EMAIL_TAKEN", RawApi.ErrorCode(await second.Content.ReadAsStringAsync()));
    }
}
