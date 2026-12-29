using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MedCore.IntegrationTests;

public record Envelope<T>(bool Success, T? Data, string? Message, JsonElement? Meta);

public class ApiClient(HttpClient client)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public HttpClient Http => client;

    public static async Task<ApiClient> LoginAsync(MedCoreApiFactory factory, string email, string password = "MedCore@2026")
    {
        // Cookies are not carried between calls: refresh tokens are passed
        // explicitly so rotation and replay can be exercised deliberately.
        var http = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = false
        });
        var response = await http.PostAsJsonAsync("/api/auth/login", new { email, password });
        if (response.StatusCode != HttpStatusCode.OK)
            throw new InvalidOperationException($"Login failed for {email}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");

        var payload = await response.Content.ReadFromJsonAsync<Envelope<LoginPayload>>(Json);
        var api = new ApiClient(http);
        api.Token = payload!.Data!.AccessToken;
        api.RefreshToken = payload.Data.RefreshToken;
        api.User = payload.Data.User;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", api.Token);
        return api;
    }

    public string? Token { get; private set; }

    public string? RefreshToken { get; private set; }

    public UserPayload? User { get; private set; }

    public async Task<(HttpStatusCode Status, Envelope<T>? Body)> GetAsync<T>(string url)
    {
        var response = await client.GetAsync(url);
        return (response.StatusCode, await ReadAsync<T>(response));
    }

    public async Task<(HttpStatusCode Status, Envelope<T>? Body)> PostAsync<T>(string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        return (response.StatusCode, await ReadAsync<T>(response));
    }

    public async Task<(HttpStatusCode Status, Envelope<T>? Body)> PatchAsync<T>(string url, object body)
    {
        var response = await client.PatchAsJsonAsync(url, body);
        return (response.StatusCode, await ReadAsync<T>(response));
    }

    public async Task<(HttpStatusCode Status, Envelope<T>? Body)> PutAsync<T>(string url, object body)
    {
        var response = await client.PutAsJsonAsync(url, body);
        return (response.StatusCode, await ReadAsync<T>(response));
    }

    private static async Task<Envelope<T>?> ReadAsync<T>(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return null;

        try
        {
            return JsonSerializer.Deserialize<Envelope<T>>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? ErrorCode(Envelope<JsonElement>? body) =>
        body?.Meta is null ? null : null;

    public record LoginPayload(string AccessToken, int ExpiresIn, string RefreshToken, UserPayload User);

    public record UserPayload(Guid Id, string Email, string FullName, string Role, Guid? HospitalId, string? HospitalName);
}

public static class JsonElementExtensions
{
    public static string? ReadErrorCode(this HttpResponseMessage response, string rawBody)
    {
        try
        {
            using var document = JsonDocument.Parse(rawBody);
            return document.RootElement.TryGetProperty("error", out var error)
                   && error.TryGetProperty("code", out var code)
                ? code.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public static class RawApi
{
    public static async Task<(System.Net.HttpStatusCode Status, string Raw)> PostRawAsync(this ApiClient api, string url, object body)
    {
        var response = await api.Http.PostAsJsonAsync(url, body);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    public static string? ErrorCode(string raw)
    {
        try
        {
            using var document = JsonDocument.Parse(raw);
            return document.RootElement.TryGetProperty("error", out var error)
                   && error.TryGetProperty("code", out var code)
                ? code.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
