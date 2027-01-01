using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace LeaveManagement.API.Tests.Infrastructure;

/// <summary>The real API on a PostgreSQL database of its own. Background services do not run by themselves.</summary>
public sealed class LeaveApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public string ConnectionString { get; private set; } = string.Empty;

    /// <summary>Only for tests that start the publisher or the consumer.</summary>
    public string? KafkaBootstrapServers { get; init; }

    /// <summary>More environment variables.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var database = new NpgsqlConnectionStringBuilder(ConnectionString);

        builder.UseEnvironment("Testing");
        builder.UseSetting("POSTGRES_HOST", database.Host);
        builder.UseSetting("POSTGRES_PORT", database.Port.ToString());
        builder.UseSetting("POSTGRES_DB", database.Database);
        builder.UseSetting("POSTGRES_USER", database.Username);
        builder.UseSetting("POSTGRES_PASSWORD", database.Password);
        builder.UseSetting("JWT_SECRET", "test-secret-key-minimum-32-characters-long");
        builder.UseSetting("JWT_ISSUER", "LeaveManagementAPI");
        builder.UseSetting("JWT_AUDIENCE", "LeaveManagementClient");
        builder.UseSetting("JWT_EXPIRY_MINUTES", "60");
        builder.UseSetting("REFRESH_TOKEN_EXPIRY_DAYS", "7");
        builder.UseSetting("KAFKA_BOOTSTRAP_SERVERS", KafkaBootstrapServers);

        foreach (var (name, value) in Settings)
        {
            builder.UseSetting(name, value);
        }

        builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
    }

    public async Task InitializeAsync()
    {
        ConnectionString = await PostgresServer.CreateDatabaseAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
    }

    public Task ResetDatabaseAsync()
    {
        return PostgresServer.ResetAsync(ConnectionString);
    }
}
