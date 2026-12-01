using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Pakar.Api.Data;
using Pakar.Api.Endpoints;
using Pakar.Api.Hubs;
using Pakar.Api.Middlewares;
using Pakar.Api.Realtime;
using Pakar.Api.Security;
using Pakar.Application.DTOs;
using Pakar.Application.Interfaces;
using Pakar.Infrastructure;
using Pakar.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Persistence: PostgreSQL (Neon in production).
var connectionString = DatabaseSetup.ResolveConnectionString(builder.Configuration);
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException(
        "No database configured. Set DATABASE_URL (Neon) or ConnectionStrings:DefaultConnection via user-secrets or environment variables.");

builder.Services.AddDbContext<AppDbContext>(options => DatabaseSetup.Configure(options, connectionString));
builder.Services.AddInfrastructureServices();

// Container Apps probes: /health/live (process up) and /health/ready (database reachable).
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

// Secrets are validated at startup so a misconfigured deployment fails fast instead of serving requests.
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .Validate(o => Encoding.UTF8.GetByteCount(o.Key) >= JwtOptions.MinKeyBytes,
        $"Jwt:Key must be at least {JwtOptions.MinKeyBytes} bytes.")
    .ValidateOnStart();

builder.Services.AddOptions<IngestOptions>()
    .Bind(builder.Configuration.GetSection(IngestOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

// Repeated sign-in, registration and password attempts are rejected with 429.
builder.Services.AddSignInRateLimits(builder.Configuration);

// Authentication: bearer JWTs issued by AuthController.
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
    {
        bearer.TokenValidationParameters = jwt.Value.CreateValidationParameters();
        bearer.Events = new JwtBearerEvents
        {
            // Browsers cannot set headers on WebSocket requests, so SignalR sends the token in the query string.
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.Request.Path.StartsWithSegments(FrameHub.Route))
                    context.Token = token;
                return Task.CompletedTask;
            },
            // FR 9, FR 15: deactivated accounts and changed roles invalidate existing tokens.
            OnTokenValidated = ActiveAccountValidator.ValidateAsync
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.AdminOnly, policy => policy.RequireRole(Roles.Admin));

builder.Services.AddControllers();
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
    options.MultipartBodyLengthLimit = Pakar.Application.Validation.ReferenceFrameRules.MaxBytes);
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the token returned by POST /api/auth/login."
    });
    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

// Live scanning: frames arrive over SignalR and are forwarded to the inference service by HTTP POST.
builder.Services.AddSignalR()
    .AddHubOptions<FrameHub>(o => o.MaximumReceiveMessageSize = FrameHub.MaxFrameBytes + 64 * 1024);

var inference = builder.Configuration.GetSection(InferenceOptions.SectionName).Get<InferenceOptions>() ?? new();
builder.Services.AddHttpClient<InferenceClient>(client =>
{
    if (!string.IsNullOrWhiteSpace(inference.BaseUrl))
        client.BaseAddress = new Uri(inference.BaseUrl);
    if (!string.IsNullOrWhiteSpace(inference.ApiKey))
        client.DefaultRequestHeaders.Add(CameraAuthMiddleware.HeaderName, inference.ApiKey);
    client.Timeout = TimeSpan.FromSeconds(inference.TimeoutSeconds);
});

builder.Services.AddSingleton<ParkingStateStore>();
var enableParkingDemo = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("ParkingDemo:Enabled");
if (enableParkingDemo)
{
    builder.Services.AddSingleton<DemoParkingObservations>();
    builder.Services.AddSingleton<IParkingObservations>(sp => sp.GetRequiredService<DemoParkingObservations>());
}
else
{
    builder.Services.AddSingleton<IParkingObservations>(sp => sp.GetRequiredService<ParkingStateStore>());
}
builder.Services.AddHostedService<CameraWatchdog>();

builder.Services.AddCors(o => o.AddPolicy("frontend", p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
                 ?? ["http://localhost:5173"])
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

await DbSeeder.SeedAsync(app);
app.Services.GetRequiredService<ParkingStateStore>().PreloadOverrides();
if (enableParkingDemo)
{
    await using var scope = app.Services.CreateAsyncScope();
    await app.Services.GetRequiredService<DemoParkingObservations>().LoadAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>());
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Pakar API V1");
        c.RoutePrefix = string.Empty;
    });
}
else
{
    // Return RFC 7807 problem details instead of leaking exception details.
    app.UseExceptionHandler();
}

app.UseCors("frontend");

// Edge devices authenticate with an API key rather than a user JWT.
app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/api/ingest") || ctx.Request.Path.StartsWithSegments("/api/internal"),
    branch => branch.UseMiddleware<CameraAuthMiddleware>());

app.UseAuthentication();
app.UseAuthorization();
// After authentication, so a password change is limited per account.
app.UseRateLimiter();

app.MapControllers();

app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });

// Manual database check for local work only; deployed hosts use /health/ready instead.
if (app.Environment.IsDevelopment())
{
    app.MapGet("/test-db", async (AppDbContext db) => new HealthCheckDto
    {
        Message = "DB Connected!",
        TotalZones = await db.Zones.CountAsync()
    }).WithTags("System");
}

app.MapAdminEndpoints();
app.MapCameraVideoEndpoints();
app.MapCameraVideoUploadEndpoints();
app.MapRoiEndpoints();
app.MapFeederEndpoints();
app.MapZoneOverrideEndpoints();
app.MapHistoryEndpoints();
app.MapPredictionEndpoints();
app.MapReferenceFrameEndpoints();
app.MapReportEndpoints();
app.MapUserEndpoints();

// Realtime: /hubs/parking, snapshot, and the API-key protected ingest endpoint.
app.MapParkingRealtime();

// Legacy occupancy hub, still consumed by Pakar.Web (Park.razor).
app.MapHub<OccupancyHub>("/occupancyHub");

if (app.Environment.IsDevelopment())
    app.MapDevEndpoints();

app.Run();
