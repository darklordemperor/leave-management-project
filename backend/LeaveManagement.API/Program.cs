using HealthChecks.UI.Client;
using LeaveManagement.API;
using LeaveManagement.API.Data;
using LeaveManagement.API.Observability;
using LeaveManagement.API.OpenApi;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
ProductionSecrets.Check(builder.Environment, builder.Configuration);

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
    $"Host={postgresHost};Port={postgresPort};Database={postgresDb};Username={postgresUser};Password={postgresPassword};"
    // All instances together have to stay below max_connections of PostgreSQL, which is 100
    + $"Maximum Pool Size={builder.Configuration["POSTGRES_MAX_POOL_SIZE"] ?? "40"}";

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
});
builder.AddObservability();
builder.Services.AddDbContext<AppDbContext, LeaveManagementDbContext>(options =>
    options.UseLeaveDatabase(connectionString));
builder.Services.AddModules(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddNpgSql(
        connectionString,
        name: "postgres",
        tags: ["db", "ready"]
    );

var app = builder.Build();

// In production somebody decides when: after a backup, with this argument
var onlyMigrate = args.Contains("--migrate");
if (onlyMigrate || app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Docker"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
    await db.MigrateOneAtATimeAsync();
}

if (onlyMigrate)
{
    return;
}

app.MapOpenApi();

app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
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

app.MapModules();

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
