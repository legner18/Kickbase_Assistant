using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Api.Realtime;
using KickbaseAssistant.Infrastructure;
using KickbaseAssistant.Infrastructure.Auth;
using KickbaseAssistant.Infrastructure.Database;
using KickbaseAssistant.Infrastructure.Monitoring;
using KickbaseAssistant.Infrastructure.Realtime;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;


var builder = WebApplication.CreateBuilder(args);

builder.Services.AddKickbaseAssistantDatabase(builder.Configuration);
builder.Services.AddKickbaseAssistantWebPush(builder.Configuration);
// Nur für die Anmeldung: prüft Kickbase-Zugangsdaten und lädt die Ligen eines neuen Kontos.
builder.Services.AddKickbaseAssistantKickbaseClient(builder.Configuration);

// Admin-Bereich: Datenübersicht, Nur-Lese-Zugang zur Datenbank, gezählte Kickbase-Aufrufe und
// Auslastung des Servers.
builder.Services.AddKickbaseAssistantMonitoring("Api");
builder.Services.AddKickbaseAssistantServerMonitor();
builder.Services.AddScoped<DataOverviewService>();
builder.Services.AddSingleton<ReadOnlyDatabase>();

builder.Services.AddControllers(options => options.Filters.Add<LeagueAccessFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR();
builder.Services.Configure<LiveHubOptions>(builder.Configuration.GetSection(LiveHubOptions.SectionName));
builder.Services.AddSingleton<LiveWorkerStatusStore>();

// Login: jede Route verlangt eine Anmeldung, außer sie ist mit [AllowAnonymous] markiert.
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.SectionName));
builder.Services.AddAuthentication(SessionAuthDefaults.Scheme)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthDefaults.Scheme, null);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(SessionAuthDefaults.AdminPolicy, policy => policy.RequireRole(SessionAuthDefaults.AdminRole));

// Höchstens 5 Login-Versuche pro Minute und Adresse. Apache reicht die echte Adresse per
// X-Forwarded-For durch; vertraut wird dem Header nur von localhost (Standard von ForwardedHeaders).
builder.Services.Configure<ForwardedHeadersOptions>(options => options.ForwardedHeaders = ForwardedHeaders.XForwardedFor);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthController.LoginRateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unbekannt",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

const string FrontendCorsPolicy = "Frontend";
builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
            ?? ["http://localhost:4200"];

        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration[$"{LiveHubOptions.SectionName}:PublishKey"]))
{
    app.Logger.LogWarning("LiveHub:PublishKey ist nicht gesetzt - der Worker kann keine Live-Updates an das Frontend senden.");
}

if (!app.Services.GetRequiredService<CredentialProtector>().IsConfigured)
{
    app.Logger.LogWarning("Accounts:EncryptionKey ist nicht gesetzt - niemand kann sich mit seinem Kickbase-Konto anmelden.");
}

if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString(ReadOnlyDatabase.ConnectionName)))
{
    app.Logger.LogWarning("ConnectionStrings:ReadOnly ist nicht gesetzt - die Datenbank-Seite im Admin-Bereich bleibt aus.");
}

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors(FrontendCorsPolicy);
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapHub<LiveHub>("/hubs/live");

app.Run();
