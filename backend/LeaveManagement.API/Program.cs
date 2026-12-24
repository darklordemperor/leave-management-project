using HealthChecks.UI.Client;
using LeaveManagement.API.Admin;
using LeaveManagement.API.Api;
using LeaveManagement.API.Auth;
using LeaveManagement.API.Data;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.LeaveRequests;
using LeaveManagement.API.Messaging;
using LeaveManagement.API.Notifications;
using LeaveManagement.API.Observability;
using LeaveManagement.API.OpenApi;
using LeaveManagement.API.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

var postgresHost = builder.Environment.IsEnvironment("Docker")
    ? "postgres"
    : builder.Configuration["POSTGRES_HOST"] ?? "localhost";
var postgresPort = builder.Environment.IsEnvironment("Docker")
    ? "5432"
    : builder.Configuration["POSTGRES_PORT"] ?? "5432";
var postgresDb = builder.Configuration["POSTGRES_DB"] ?? "leavedb";
var postgresUser = builder.Configuration["POSTGRES_USER"] ?? "admin";
var postgresPassword = builder.Configuration["POSTGRES_PASSWORD"] ?? "secret123";
var connectionString =
    $"Host={postgresHost};Port={postgresPort};Database={postgresDb};Username={postgresUser};Password={postgresPassword}";

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
});
builder.AddObservability();
builder.Services.AddSignalR();
builder.Services.AddDbContext<LeaveManagementDbContext>(options =>
    // Deadlocks count as transient failures, so the transaction that PostgreSQL ended runs again
    options.UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(1), null)));
builder.Services.AddScoped<ITransactionRunner, TransactionRunner>();
builder.Services.AddMessaging();
builder.Services.AddScoped<IAuthRepository, AuthRepository>();
builder.Services.AddScoped<ILeaveRequestRepository, LeaveRequestRepository>();
builder.Services.AddScoped<INotificationRepository, NotificationRepository>();
builder.Services.AddScoped<IAdminRepository, AdminRepository>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<LeaveRequestService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddHostedService<LeaveRequestExpiryService>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = builder.Configuration["JWT_ISSUER"] ?? "LeaveManagementAPI",
            ValidAudience = builder.Configuration["JWT_AUDIENCE"] ?? "LeaveManagementClient",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(
                builder.Configuration["JWT_SECRET"] ?? "your-super-secret-key-minimum-32-characters")),
            NameClaimType = "username",
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];

                if (!string.IsNullOrEmpty(accessToken)
                    && context.HttpContext.Request.Path.StartsWithSegments("/hubs/notifications"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy
            .WithOrigins("http://localhost:4200")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddHealthChecks()
    .AddNpgSql(
        connectionString,
        name: "postgres",
        tags: ["db", "ready"]
    );

var app = builder.Build();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Docker"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
    await db.Database.MigrateAsync();
}

app.MapOpenApi();

app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

app.MapHub<NotificationHub>("/hubs/notifications");
app.MapAuthEndpoints();
app.MapLeaveRequestEndpoints();
app.MapNotificationEndpoints();
app.MapAdminEndpoints();

app.MapGet("/", () => ApiResults.Ok(new
{
    Name = "Leave Management API",
    Status = "Running",
    Health = "/health",
    OpenApi = "/openapi/v1.json"
}))
.WithName("GetApiInfo")
.WithSummary("Get API information")
.WithDescription("Returns basic service metadata and links to health and OpenAPI endpoints.");

app.Run();

public partial class Program;
