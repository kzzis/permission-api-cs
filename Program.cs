using Microsoft.AspNetCore.Authentication.JwtBearer;

var builder = WebApplication.CreateBuilder(args);

var tenantId = builder.Configuration["AzureAd:TenantId"];
var clientId = builder.Configuration["AzureAd:ClientId"];
if (string.IsNullOrEmpty(tenantId) || string.IsNullOrEmpty(clientId)
    || string.IsNullOrEmpty(builder.Configuration["AzureAd:ClientSecret"]))
    throw new InvalidOperationException("AzureAd:TenantId / ClientId / ClientSecret are required.");

// Validates signature, issuer, audience and expiry against Entra's v2.0 metadata.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.Authority = $"https://login.microsoftonline.com/{tenantId}/v2.0";
        o.TokenValidationParameters.ValidAudiences = [clientId, $"api://{clientId}"];
        o.TokenValidationParameters.RoleClaimType = "roles";
    });

// Only the calling app that holds this app role (the Power Automate app) may call the API.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Caller", p => p.RequireRole("Permissions.Check"));

builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<GraphEmployeeLookup>();
builder.Services.AddSingleton<PermissionRules>();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

// GET /permissions/check?user=<upn or mail>&resource=<name>  ->  { "allowed": true|false }
app.MapGet("/permissions/check", async (
    string? user, string? resource,
    GraphEmployeeLookup lookup, PermissionRules rules, ILogger<Program> log) =>
{
    if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(resource))
        return Results.BadRequest(new { error = "user and resource are required" });
    try
    {
        var employeeId = await lookup.GetEmployeeIdAsync(user);
        // Unknown user / no employeeId -> deny (fail closed)
        return Results.Ok(new { allowed = employeeId is not null && rules.CanView(employeeId, resource) });
    }
    catch (Exception e)
    {
        log.LogError(e, "permission check failed");
        return Results.Json(new { allowed = false }, statusCode: 500); // errors never grant access
    }
}).RequireAuthorization("Caller");

app.Run();
