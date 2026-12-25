using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LeaveManagement.API.Data;

public static class DatabaseExtensions
{
    private const long MigrationLock = 7_201_002;

    public static DbContextOptionsBuilder UseLeaveDatabase(this DbContextOptionsBuilder options, string connectionString)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString)
        {
            // Otherwise PostgreSQL first looks in the schema with the name of the user. A user "leave" would not find the
            // history of the migrations there and create everything again
            SearchPath = "public"
        };
        // Deadlocks count as transient failures, so the transaction that PostgreSQL ended runs again
        return options.UseNpgsql(
            settings.ConnectionString, npgsql => npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(1), null));
    }

    /// <summary>
    /// For instances that start together: one creates the tables, the others wait for it. The lock of EF Core alone
    /// does not hold them back from a new database.
    /// </summary>
    public static async Task MigrateOneAtATimeAsync(
        this LeaveManagementDbContext db,
        CancellationToken cancellationToken = default)
    {
        // In the database that always exists, because ours may not yet. Closing the connection releases the lock
        var connectionString = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Database = "postgres",
            Pooling = false
        };
        await using var connection = new NpgsqlConnection(connectionString.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"SELECT pg_advisory_lock({MigrationLock})", connection)
        {
            CommandTimeout = 0
        };
        await command.ExecuteNonQueryAsync(cancellationToken);

        await db.Database.MigrateAsync(cancellationToken);
    }
}
