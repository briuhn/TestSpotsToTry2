using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.JSInterop;

namespace SpotsToTry2;

public sealed record Spot
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Area { get; set; } = "Colorado Springs";
    public string Category { get; set; } = "Coffee";
    public string Address { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool Visited { get; set; }
    public int? Rating { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record Origins
{
    public string HomeAddress { get; set; } = "";
    public string ParentsAddress { get; set; } = "";
}

public sealed class SpotStore(HttpClient http, IConfiguration config, IJSRuntime js)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private readonly string url = config["Supabase:Url"]?.Trim().TrimEnd('/') ?? "";
    private readonly string key = config["Supabase:PublishableKey"]?.Trim() ?? "";
    private const string SessionKey = "spots.session";
    private Session? session;

    public bool IsPreview => url.Length == 0 && key.Length == 0;
    public bool IsSignedIn => IsPreview || session is not null;

    public async Task RestoreAsync()
    {
        if (IsPreview) return;
        if (key.Length == 0 || !Uri.TryCreate(url, UriKind.Absolute, out var project) || project.Scheme != "https")
            throw new InvalidOperationException("Set a Supabase HTTPS project URL and publishable key in appsettings.json.");

        session = await ReadAsync<Session>("sessionStorage", SessionKey + url);
    }

    public async Task SignInAsync(string email, string password)
    {
        await AuthenticateAsync("password", new { email, password }, "Sign-in failed. Check your email and password.");
    }

    public async Task SignOutAsync()
    {
        session = null;
        await js.InvokeVoidAsync("sessionStorage.removeItem", SessionKey + url);
    }

    public async Task<List<Spot>> LoadSpotsAsync()
    {
        if (IsPreview)
            return await ReadAsync<List<Spot>>("localStorage", "spots.preview.list") ??
            [
                new() { Name = "Garden of the Gods", Category = "Trail", Address = "Garden of the Gods, Colorado Springs, CO", Notes = "Go early and walk the Central Garden Trail." },
                new() { Name = "Denver Botanic Gardens", Category = "Other", Area = "Denver Metro", Address = "Denver Botanic Gardens, York Street, Denver, CO", Notes = "Save for a sunny afternoon." },
                new() { Name = "Red Rocks Park", Category = "Trail", Area = "Denver Metro", Address = "Red Rocks Park, Morrison, CO", Visited = true, Rating = 5 }
            ];

        using var response = await SendAsync(HttpMethod.Get, "spots?order=created_at.desc");
        return await response.Content.ReadFromJsonAsync<List<Spot>>(Json) ?? [];
    }

    public async Task<Origins> LoadOriginsAsync()
    {
        if (IsPreview)
            return await ReadAsync<Origins>("localStorage", "spots.preview.origins") ?? new();

        using var response = await SendAsync(HttpMethod.Get, "spot_origins?select=home_address,parents_address");
        return (await response.Content.ReadFromJsonAsync<List<Origins>>(Json))?.SingleOrDefault() ?? new();
    }

    public async Task SaveSpotAsync(Spot spot, List<Spot> updated)
    {
        if (IsPreview)
        {
            await WriteAsync("localStorage", "spots.preview.list", updated);
            return;
        }

        using var response = await SendAsync(HttpMethod.Post, "spots?on_conflict=id", spot, "resolution=merge-duplicates");
    }

    public async Task DeleteSpotAsync(Guid id, List<Spot> updated)
    {
        if (IsPreview)
        {
            await WriteAsync("localStorage", "spots.preview.list", updated);
            return;
        }

        using var response = await SendAsync(HttpMethod.Delete, $"spots?id=eq.{id}");
    }

    public async Task SaveOriginsAsync(Origins origins)
    {
        if (IsPreview)
        {
            await WriteAsync("localStorage", "spots.preview.origins", origins);
            return;
        }

        using var response = await SendAsync(HttpMethod.Post, "spot_origins?on_conflict=user_id", origins, "resolution=merge-duplicates");
    }

    private async Task AuthenticateAsync(string grant, object data, string error)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{url}/auth/v1/token?grant_type={grant}");
        request.Headers.Add("apikey", key);
        request.Content = JsonContent.Create(data, options: Json);
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            if (grant == "refresh_token" && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                await SignOutAsync();

            throw new InvalidOperationException(error);
        }

        var token = await response.Content.ReadFromJsonAsync<AuthToken>(Json)
            ?? throw new InvalidOperationException("Supabase returned an empty session.");
        session = new(token.AccessToken, token.RefreshToken, DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn));
        await WriteAsync("sessionStorage", SessionKey + url, session);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, string? prefer = null)
    {
        if (session is null)
            throw new InvalidOperationException("Sign in to access your spots.");

        if (session.ExpiresAt <= DateTimeOffset.UtcNow.AddMinutes(1))
            await AuthenticateAsync("refresh_token", new { session.RefreshToken }, "Could not renew your session. Try again or sign in.");

        using var request = new HttpRequestMessage(method, $"{url}/rest/v1/{path}");
        request.Headers.Add("apikey", key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        if (prefer is not null) request.Headers.Add("Prefer", prefer);

        var response = await http.SendAsync(request);
        if (response.IsSuccessStatusCode) return response;

        var status = response.StatusCode;
        response.Dispose();
        if (status == HttpStatusCode.Unauthorized)
            await SignOutAsync();

        throw new InvalidOperationException(status switch
        {
            HttpStatusCode.Unauthorized => "Your session expired. Sign in again.",
            HttpStatusCode.Forbidden => "Supabase denied access. Check the account and database policies.",
            _ => "Supabase could not complete the request. Check the database setup and try again."
        });
    }

    private async Task<T?> ReadAsync<T>(string storage, string storageKey)
    {
        var value = await js.InvokeAsync<string?>($"{storage}.getItem", storageKey);
        return value is null ? default : JsonSerializer.Deserialize<T>(value, Json);
    }

    private ValueTask WriteAsync<T>(string storage, string storageKey, T value) =>
        js.InvokeVoidAsync($"{storage}.setItem", storageKey, JsonSerializer.Serialize(value, Json));

    private sealed record Session(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);
    private sealed record AuthToken(string AccessToken, string RefreshToken, int ExpiresIn);
}
