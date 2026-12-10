using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

// Looks up the employeeId attribute in Entra via Microsoft Graph (app permission: User.Read.All).
public class GraphEmployeeLookup(HttpClient http, IMemoryCache cache, IConfiguration cfg)
{
    private static readonly TimeSpan EmployeeTtl = TimeSpan.FromMinutes(5);

    private Task<string> GetGraphTokenAsync() =>
        cache.GetOrCreateAsync("graph-token", async e =>
        {
            var res = await http.PostAsync(
                $"https://login.microsoftonline.com/{cfg["AzureAd:TenantId"]}/oauth2/v2.0/token",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = cfg["AzureAd:ClientId"]!,
                    ["client_secret"] = cfg["AzureAd:ClientSecret"]!,
                    ["scope"] = "https://graph.microsoft.com/.default",
                }));
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(root.GetProperty("expires_in").GetInt32() - 60);
            return root.GetProperty("access_token").GetString()!;
        })!;

    // Returns the employeeId, or null if the user or the attribute does not exist.
    public Task<string?> GetEmployeeIdAsync(string upn) =>
        cache.GetOrCreateAsync($"emp:{upn.ToLowerInvariant()}", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = EmployeeTtl;
            var req = new HttpRequestMessage(HttpMethod.Get,
                $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(upn)}?$select=employeeId");
            req.Headers.Authorization = new("Bearer", await GetGraphTokenAsync());
            var res = await http.SendAsync(req);
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            return doc.RootElement.TryGetProperty("employeeId", out var v) && v.ValueKind == JsonValueKind.String
                && v.GetString() is { Length: > 0 } id ? id : null;
        });
}
