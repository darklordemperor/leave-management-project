using LeaveManagement.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Admin;

public sealed class ReportExportTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>
{
    /// <summary>More than the 10,000 rows where an export used to end without a word, and many with the same time.</summary>
    private const int Rows = 10_500;

    [Fact]
    public async Task The_activity_export_has_every_row_once()
    {
        await factory.QueryAsync(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO leave."ActivityLogs" ("Id", "ActorUserId", "Action", "Message", "CreatedAt")
            SELECT gen_random_uuid(), gen_random_uuid(), 0, 'Row ' || n, TIMESTAMPTZ '2027-01-01' + (n / 700) * INTERVAL '1 minute'
            FROM generate_series(1, {Rows}) AS n
            """));

        var ids = await ExportAsync("/api/admin/reports/activity-logs.csv");

        Assert.Equal(Rows, ids.Count);
        Assert.Equal(Rows, ids.Distinct().Count());
    }

    [Fact]
    public async Task The_leave_export_has_every_row_once()
    {
        var employee = await factory.AddEmployeeAsync();
        await factory.QueryAsync(db => db.Database.ExecuteSqlAsync($"""
            INSERT INTO leave."LeaveRequests"
                ("Id", "EmployeeId", "LeaveType", "StartDate", "EndDate", "Days", "Reason", "Status", "IdempotencyKey", "CreatedAt", "UpdatedAt", "ExpiresAt")
            SELECT gen_random_uuid(), {employee.Id}, 'Annual', DATE '2027-03-01', DATE '2027-03-01', 1, 'Row', 4, 'key-' || n,
                TIMESTAMPTZ '2027-01-01' + (n / 700) * INTERVAL '1 minute', now(), now()
            FROM generate_series(1, {Rows}) AS n
            """));

        var ids = await ExportAsync("/api/admin/reports/leave-requests.csv");

        Assert.Equal(Rows, ids.Count);
        Assert.Equal(Rows, ids.Distinct().Count());
    }

    private async Task<List<string>> ExportAsync(string path)
    {
        var client = await factory.HrAdminClientAsync();
        var csv = await client.GetStringAsync(path);
        return [.. csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.Split(',')[0])];
    }
}
