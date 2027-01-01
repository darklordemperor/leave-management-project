using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.API.Tests.LeaveRequests;

/// <summary>Days of the year before, and the part of a year until somebody leaves.</summary>
public sealed class CarryOverAndLeavingTests
{
    private static readonly BalanceChangeSource Source = new(Guid.NewGuid(), new DateTime(2027, 1, 5, 0, 0, 0, DateTimeKind.Utc));
    private static readonly LeaveTypeDefinition Annual =
        LeaveTypeDefinition.BuiltIn(new LeavePolicy()).Single(type => type.Name == LeaveType.Annual);

    [Fact]
    public void Leave_uses_carried_over_days_first_and_gives_them_back_last()
    {
        var profile = StartedYear(left: 3);
        var request = Take(profile, 5);
        Assert.Equal((8, 0), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));

        // Two of the five days are of this year
        profile.GiveDaysBack(request, new Dictionary<int, decimal> { [2027] = 1 }, BalanceChangeReason.HolidayReturned, Source);
        Assert.Equal((9, 0), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));
        profile.GiveDaysBack(request, new Dictionary<int, decimal> { [2027] = 2 }, BalanceChangeReason.HolidayReturned, Source);
        Assert.Equal((11, 1), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));

        profile.GiveLeaveBack(request, Source);
        Assert.Equal((13, 3), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));
        profile.ExpireCarriedOverDays(Source);
        Assert.Equal((10, 0), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));
    }

    [Fact]
    public void Leave_booked_ahead_and_leave_of_the_year_before_change_the_carried_over_days()
    {
        var profile = new EmployeeProfile { BalanceYear = 2026, AnnualLeaveBalance = 4 };
        var ahead = Take(profile, 1, 2027);
        var before = Take(profile, 1, 2026);
        Assert.True(profile.TryStartYear(2027, 10, 5, new Dictionary<string, decimal>(), 5, Source));
        Assert.Equal((12, 2), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));

        profile.GiveLeaveBack(before, Source);
        Assert.Equal((13, 3), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));
        profile.GiveLeaveBack(ahead, Source);
        Assert.Equal((14, 3), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));

        // HR has the last word
        profile.SetBalance(LeaveType.Annual, 2, BalanceChangeReason.AdjustedByHr, Source);
        Assert.Equal(2, profile.CarriedOverDaysLeft);
    }

    [Theory]
    [InlineData("2027-03-31", 2.5)]
    [InlineData("2027-01-04", 1)] // 0.83
    [InlineData("2027-12-31", 10)]
    [InlineData("2028-02-15", 10)]
    public void Who_leaves_keeps_the_days_of_the_months_until_then(string lastDay, double expected)
    {
        var profile = StartedYear(left: 0);

        profile.SetLastWorkingDay(DateOnly.Parse(lastDay), Source);
        Assert.Equal((decimal)expected, profile.AnnualLeaveBalance);
        Assert.Equal(0, profile.LeavingDaysTooMany);

        profile.SetLastWorkingDay(null, Source);
        Assert.Equal(10, profile.AnnualLeaveBalance);
        Assert.Equal(10, profile.BalanceChanges.Where(change => change is { Year: 2027, LeaveType: LeaveType.Annual }).Sum(change => change.Days));
    }

    [Fact]
    public void Days_that_were_used_already_are_only_shown()
    {
        var profile = StartedYear(left: 0);
        var request = Take(profile, 8);

        profile.SetLastWorkingDay(new DateOnly(2027, 6, 30), Source);
        Assert.Equal((0, 3), (profile.AnnualLeaveBalance, profile.LeavingDaysTooMany));

        // What comes back settles them first
        profile.GiveLeaveBack(request, Source);
        Assert.Equal((5, 0), (profile.AnnualLeaveBalance, profile.LeavingDaysTooMany));
        profile.SetLastWorkingDay(new DateOnly(2027, 9, 30), Source);
        Assert.Equal(7.5m, profile.AnnualLeaveBalance);
    }

    [Fact]
    public void Who_joins_and_leaves_in_one_year_keeps_the_share_of_the_months_between()
    {
        var profile = new EmployeeProfile { BalanceYear = 2027, JoinedAt = new DateTime(2027, 7, 1, 0, 0, 0, DateTimeKind.Utc) };
        profile.Start(5, 5, new Dictionary<string, decimal>(), Source);

        profile.SetLastWorkingDay(new DateOnly(2027, 9, 15), Source);

        Assert.Equal(2.5m, profile.AnnualLeaveBalance);
    }

    [Fact]
    public void The_next_year_of_somebody_who_leaves_in_it_is_shorter_before_and_after_the_rollover()
    {
        var profile = new EmployeeProfile { BalanceYear = 2026, AnnualLeaveBalance = 2 };
        profile.SetLastWorkingDay(new DateOnly(2027, 3, 31), Source);
        Assert.Equal(2, profile.AnnualLeaveBalance);
        Assert.Equal(2.5m, profile.DaysLeftIn(2027, Annual));
        Assert.Equal(0, profile.DaysLeftIn(2028, Annual));

        Assert.True(profile.TryStartYear(2027, 10, 5, new Dictionary<string, decimal>(), 5, Source));

        Assert.Equal((4.5m, 2), (profile.AnnualLeaveBalance, profile.CarriedOverDaysLeft));
    }

    [Theory]
    [InlineData("03-31", "2027-03-30", 2027)]
    [InlineData("03-31", "2027-03-31", 2028)]
    [InlineData("02-29", "2027-02-10", 2027)]
    public void A_new_expiry_date_that_is_over_counts_from_the_next_year_on(string expiry, string today, int firstYear)
    {
        var policy = new LeavePolicy();
        policy.SetCarryOverExpiry(expiry, DateOnly.Parse(today));

        Assert.Null(policy.CarryOverExpiresOn(firstYear - 1));
        Assert.Equal(firstYear, policy.CarryOverExpiresOn(firstYear)!.Value.Year);
        Assert.Equal(expiry == "02-29" ? 28 : 31, policy.CarryOverExpiresOn(2027 + firstYear % 2027)!.Value.Day);
    }

    [Theory]
    [InlineData(new[] { "Monday", "tuesday", "Wednesday" }, 3)]
    [InlineData(new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" }, 6)]
    public void A_week_costs_the_days_on_which_somebody_works(string[] names, int expected)
    {
        var workWeek = WorkWeek.Parse(names)!.Value;
        var monday = new DateOnly(2027, 3, 1);

        Assert.Equal(expected, LeaveRequest.CountWorkingDays(monday, monday.AddDays(6), workingDays: workWeek));
        Assert.Equal(expected * 3 + 1, LeaveRequest.CountWorkingDays(monday, monday.AddDays(21), workingDays: workWeek));
        Assert.Equal(
            expected - 1, LeaveRequest.CountWorkingDays(monday, monday.AddDays(6), new HashSet<DateOnly> { monday }, workingDays: workWeek));
        Assert.Equal(names, WorkWeek.ToNames(workWeek), StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData]
    [InlineData("Someday")]
    [InlineData("1")]
    [InlineData("Monday", "")]
    public void Unknown_days_are_refused(params string[] names)
    {
        Assert.Null(WorkWeek.Parse(names));
    }

    /// <summary>10 annual days of 2027, and those left of 2026.</summary>
    private static EmployeeProfile StartedYear(decimal left)
    {
        var profile = new EmployeeProfile { BalanceYear = 2026, AnnualLeaveBalance = left };
        profile.TryStartYear(2027, 10, 5, new Dictionary<string, decimal>(), 5, Source);
        return profile;
    }

    private static LeaveRequest Take(EmployeeProfile profile, decimal days, int year = 2027)
    {
        var charged = profile.ChargeTo(Annual, new Dictionary<int, decimal> { [year] = days });
        Assert.True(profile.TryTakeLeave(Annual, charged, Source, out var carriedOver));
        var request = new LeaveRequest { LeaveType = LeaveType.Annual, Days = 0, CarriedOver = carriedOver };
        request.Charge(charged);
        return request;
    }
}
