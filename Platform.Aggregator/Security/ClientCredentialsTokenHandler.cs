using System.Net.Http.Headers;
using System.Text.Json;

namespace Platform.Aggregator.Security;

/// <summary>
/// Client Credentials Flow (Лаб. 09, Частина 2): Aggregator отримує токен у IdentityServer (client «aggregator_service») і додає його
/// до кожного gRPC-виклику мікросервісів. У токені немає user context (sub), лише ідентичність сервісу та scopes *.read.
/// Токен кешується до закінчення терміну дії.
/// </summary>
public sealed class ClientCredentialsTokenHandler(
    IHttpClientFactory factory, IConfiguration configuration, ILogger<ClientCredentialsTokenHandler> logger) : DelegatingHandler
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string? _token;
    private static DateTime _expiresAt = DateTime.MinValue;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetTokenAsync(ct));
        return await base.SendAsync(request, ct);
    }

    private async Task<string> GetTokenAsync(CancellationToken ct)
    {
        if (_token is not null && DateTime.UtcNow < _expiresAt) return _token;

        await Gate.WaitAsync(ct);
        try
        {
            if (_token is not null && DateTime.UtcNow < _expiresAt) return _token;

            var authority = configuration["IdentityServer:Authority"]?.TrimEnd('/')
                ?? throw new InvalidOperationException("IdentityServer:Authority is not configured");
            var client = factory.CreateClient("identity-token");
            using var response = await client.PostAsync($"{authority}/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = configuration["IdentityServer:ClientId"] ?? "aggregator_service",
                ["client_secret"] = configuration["IdentityServer:ClientSecret"] ?? "aggregator_secret",
                ["scope"] = "recommendations.read wardrobe.read feedback.read"
            }), ct);
            response.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            _token = doc.RootElement.GetProperty("access_token").GetString()!;
            var seconds = doc.RootElement.GetProperty("expires_in").GetInt32();
            _expiresAt = DateTime.UtcNow.AddSeconds(Math.Max(seconds - 60, 30));
            logger.LogInformation("Client credentials token obtained from IdentityServer, valid for {Seconds} s", seconds);
            return _token;
        }
        finally
        {
            Gate.Release();
        }
    }
}
