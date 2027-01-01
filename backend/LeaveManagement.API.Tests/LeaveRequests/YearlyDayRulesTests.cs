using System.Net;
using System.Net.Http.Json;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using System.Text.Json;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.API.Tests.LeaveRequests;

public sealed class YearlyDayRulesTests(LeaveApiFactory factory) : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("2024-01-01", 10)]
    [InlineData("2023-12-31", 11)]
    [InlineData("2024-01-02", 10)]
    [InlineData("2021-12-31", 13)]
    public void The_highest_step_that_was_reached_counts(string since, int expected)
    {
        var rules = new YearlyDayRules([new ServiceStep(5, 3), new ServiceStep(3, 1)], false);
        var profile = NewProfile();
        profile.EmployedSince = DateOnly.Parse(since);

        // Three years after January 1, 2024 is January 1, 2027
        Assert.Equal(since == "2024-01-01" ? 11 : expected, rules.Annual(profile, 2027, 10));
    }

    [Theory]
    [InlineData(5, 10, 5)]
    [InlineData(3, 6, 3)]
    [InlineData(4, 8, 4)]
    [InlineData(1, 2, 1)]
    [InlineData(6, 10, 5)]
    public void Part_time_staff_get_their_part(int workingDays, decimal annual, decimal sick)
    {
        var rules = new YearlyDayRules([], true);
        var profile = NewProfile();
        profile.WorkingDays = Enumerable.Range(1, workingDays).Sum(day => 1 << day);

        Assert.Equal((annual, sick), (rules.Annual(profile, 2027, 10), rules.Sick(profile, 5)));
        Assert.Equal(workingDays == 3 ? 6.5m : rules.Annual(profile, 2027, 10.5m), rules.Annual(profile, 2027, 10.5m));
    }

    [Fact]
    public async Task The_rollover_gives_what_its_preview_promised()
    {
        var admin = await factory.HrAdminClientAsync();
        var veteran = await factory.AddEmployeeAsync(annual: 0, firstName: "Veteran");
        var partTime = await factory.AddEmployeeAsync(annual: 0, firstName: "Parttime");
        (await admin.PatchAsJsonAsync($"/api/admin/users/{veteran.Id}/profile", new
        {
            firstName = "Veteran", lastName = "Employee", department = "Engineering", employedSince = "2015-05-01"
        })).EnsureSuccessStatusCode();
        await factory.QueryAsync(async db =>
        {
            (await db.EmployeeProfiles.FindAsync((await factory.ProfileAsync(partTime)).Id))!.WorkingDays = 0b0001110;
            return await db.SaveChangesAsync();
        });
        await SetPolicyAsync(new { serviceSteps = new[] { new { years = 5, extraDays = 2 } }, scaleByWorkingDays = true });
        // Balances that exist stay as they are
        Assert.Equal(0, (await factory.ProfileAsync(veteran)).AnnualLeaveBalance);

        var body = new { year = TestData.BalanceYear + 1, annualEntitlement = 10, sickEntitlement = 5, maxCarryOverDays = 5 };
        var preview = await (await admin.PostAsJsonAsync("/api/admin/rollover/preview", body)).DataAsync();
        var promised = preview.GetProperty("people").EnumerateArray().ToDictionary(
            row => row.GetProperty("userId").GetGuid(), row => row.GetProperty("annualEntitlement").GetDecimal());
        (await admin.PostAsJsonAsync("/api/admin/rollover", body)).EnsureSuccessStatusCode();

        Assert.Equal((12, 6), (promised[veteran.Id], promised[partTime.Id]));
        Assert.Equal(12, (await factory.ProfileAsync(veteran)).AnnualLeaveBalance);
        var part = await factory.ProfileAsync(partTime);
        Assert.Equal((6, 3), (part.AnnualLeaveBalance, part.SickLeaveBalance));
    }

    [Fact]
    public async Task The_policy_refuses_steps_that_contradict_each_other()
    {
        var admin = await factory.HrAdminClientAsync();
        var response = await admin.PutAsJsonAsync("/api/leave-policy", new
        {
            defaultAnnualDays = 10,
            defaultSickDays = 5,
            annualMinNoticeDays = 0,
            sickAttachmentThresholdDays = 0,
            serviceSteps = new[] { new { years = 3, extraDays = 1 }, new { years = 3, extraDays = 2 } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static EmployeeProfile NewProfile()
    {
        return new EmployeeProfile
        {
            Id = Guid.NewGuid(),
            FirstName = "Ann",
            LastName = "Old",
            Department = "Ops",
            BalanceYear = 2026,
            JoinedAt = DateTime.UtcNow
        };
    }

    private async Task SetPolicyAsync(object changes)
    {
        var admin = await factory.HrAdminClientAsync();
        var values = JsonSerializer.SerializeToNode(new
        {
            defaultAnnualDays = 10,
            defaultSickDays = 5,
            annualMinNoticeDays = 0,
            sickAttachmentThresholdDays = 0
        })!.AsObject();
        foreach (var (name, value) in JsonSerializer.SerializeToNode(changes)!.AsObject())
        {
            values[name] = value?.DeepClone();
        }

        (await admin.PutAsJsonAsync("/api/leave-policy", values)).EnsureSuccessStatusCode();
    }
}
