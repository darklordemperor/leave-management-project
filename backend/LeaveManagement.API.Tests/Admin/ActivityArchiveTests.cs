using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeaveManagement.API.Tests.Admin;

public sealed class ActivityArchiveTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2027, 5, 15, 10, 0, 0, DateTimeKind.Utc);
    private readonly string folder = Directory.CreateTempSubdirectory("leave-archive-").FullName;
    private LeaveApiFactory factory = null!;

    public async Task InitializeAsync()
    {
        factory = new LeaveApiFactory { Settings = new Dictionary<string, string> { ["ATTACHMENTS_DIR"] = folder } };
        await factory.InitializeAsync();
        await AddAsync(new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc), "=1+1 \"quoted\"");
        await AddAsync(new DateTime(2027, 2, 28, 23, 59, 59, DateTimeKind.Utc), "End of February");
        await AddAsync(new DateTime(2027, 3, 31, 12, 0, 0, DateTimeKind.Utc), "March");
        await AddAsync(new DateTime(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc), "April");
        await AddAsync(Now, "May");
    }

    public async Task DisposeAsync()
    {
        await factory.DisposeAsync();
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task Old_months_move_into_files_that_HR_can_download()
    {
        await SetMonthsAsync(1);
        await RunAsync();
        await RunAsync();

        Assert.Equal(["April", "May"], await MessagesAsync());
        var hr = await factory.HrAdminClientAsync();
        var archives = (await (await hr.GetAsync("/api/activity-archives")).DataAsync()).EnumerateArray().ToList();
        Assert.Equal(["2027-03-01", "2027-02-01"], archives.Select(archive => archive.GetProperty("month").GetString()));
        Assert.Equal([1, 2], archives.Select(archive => archive.GetProperty("entries").GetInt32()));

        var file = await hr.GetAsync($"/api/activity-archives/{archives[1].GetProperty("id").GetGuid()}");
        Assert.Equal("activity-log-2027-02.csv", file.Content.Headers.ContentDisposition!.FileName);
        var lines = (await file.Content.ReadAsStringAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        // Not a formula for Excel
        Assert.Contains("\"'=1+1 \"\"quoted\"\"\"", lines[1]);
        Assert.Contains("\"hradmin\"", lines[1]);
        Assert.Contains("End of February", lines[2]);
    }

    [Fact]
    public async Task Nothing_moves_until_HR_sets_a_period()
    {
        await RunAsync();

        Assert.Equal(5, (await MessagesAsync()).Count);
        var hr = await factory.HrAdminClientAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await PutPolicyAsync(hr, -1)).StatusCode);
        (await PutPolicyAsync(hr, 24)).EnsureSuccessStatusCode();
        Assert.Equal(
            24, (await (await hr.GetAsync("/api/leave-policy")).DataAsync()).GetProperty("activityLogRetentionMonths").GetInt32());
        Assert.Contains((await MessagesAsync()), message => message.EndsWith("activity log kept 24 months."));
    }

    [Fact]
    public async Task Entries_stay_when_the_file_cannot_be_written_and_an_older_file_is_never_replaced()
    {
        await SetMonthsAsync(1);
        // A folder in place of the file
        var blocked = Directory.CreateDirectory(Path.Combine(folder, "activity-log-2027-02-1.csv.gz"));
        await RunAsync();
        Assert.Equal(5, (await MessagesAsync()).Count);

        blocked.Delete();
        await RunAsync();
        await AddAsync(new DateTime(2027, 2, 10, 0, 0, 0, DateTimeKind.Utc), "Late");
        await RunAsync();

        Assert.Equal(["April", "May"], await MessagesAsync());
        Assert.Equal(
            ["activity-log-2027-02-1.csv.gz", "activity-log-2027-02-2.csv.gz", "activity-log-2027-03-1.csv.gz"],
            Directory.GetFiles(folder).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Two_instances_archive_a_month_once()
    {
        await SetMonthsAsync(1);

        await Task.WhenAll(RunAsync(), RunAsync(), RunAsync());
        await RunAsync();

        Assert.Equal(2, await factory.QueryAsync(db => db.ActivityArchives.CountAsync()));
        Assert.Equal(3, await factory.QueryAsync(db => db.ActivityArchives.SumAsync(archive => archive.Entries)));
    }

    [Fact]
    public async Task Only_HR_sees_the_files()
    {
        var manager = factory.ClientFor(await factory.AddManagerAsync());

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/activity-archives")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/activity-archives/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await (await factory.HrAdminClientAsync()).GetAsync($"/api/activity-archives/{Guid.NewGuid()}")).StatusCode);
    }

    private static Task<HttpResponseMessage> PutPolicyAsync(HttpClient hr, int months)
    {
        return hr.PutAsJsonAsync("/api/leave-policy", new
        {
            defaultAnnualDays = 10, defaultSickDays = 5, annualMinNoticeDays = 0, sickAttachmentThresholdDays = 0,
            activityLogRetentionMonths = months
        });
    }

    private Task<int> SetMonthsAsync(int months)
    {
        return factory.QueryAsync(db => db.LeavePolicies.ExecuteUpdateAsync(
            set => set.SetProperty(policy => policy.ActivityLogRetentionMonths, months)));
    }

    private Task<List<string>> MessagesAsync()
    {
        return factory.QueryAsync(db => db.ActivityLogs.OrderBy(log => log.CreatedAt).Select(log => log.Message).ToListAsync());
    }

    private Task<int> AddAsync(DateTime createdAt, string message)
    {
        return factory.QueryAsync(db =>
        {
            db.ActivityLogs.Add(new ActivityLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = IdentityModel.SeedHrAdminId,
                Action = ActivityAction.SettingsChanged,
                Message = message,
                CreatedAt = createdAt
            });
            return db.SaveChangesAsync();
        });
    }

    private Task RunAsync()
    {
        return new LeaveMaintenanceService(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            factory.Services.GetRequiredService<LeaveMetrics>(),
            NullLogger<LeaveMaintenanceService>.Instance).RunAsync(Now, default);
    }
}
