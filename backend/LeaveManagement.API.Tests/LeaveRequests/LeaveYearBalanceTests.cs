using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.API.Tests.LeaveRequests;

/// <summary>Which year pays for leave, without a database.</summary>
public sealed class LeaveYearBalanceTests
{
    private static readonly BalanceChangeSource Source = new(Guid.NewGuid(), new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    private static readonly Dictionary<string, decimal> NoOthers = [];
    private static readonly LeaveTypeDefinition Annual = LeaveTypeDefinition.BuiltIn(new LeavePolicy())[0];
    private static readonly LeaveTypeDefinition Study = new() { Name = "Study", ThaiName = "ลาเรียน", DefaultDays = 3 };

    [Fact]
    public void Leave_over_new_year_is_split_by_the_working_days_of_each_year()
    {
        // Wednesday 30 December 2026 to Tuesday 5 January 2027, and New Year is a holiday
        var days = LeaveRequest.CountWorkingDaysByYear(
            new DateOnly(2026, 12, 30), new DateOnly(2027, 1, 5), new HashSet<DateOnly> { new(2027, 1, 1) });

        Assert.Equal(new Dictionary<int, decimal> { [2026] = 2, [2027] = 2 }, days);
        Assert.Empty(LeaveRequest.CountWorkingDaysByYear(new DateOnly(2027, 1, 2), new DateOnly(2027, 1, 3)));
    }

    [Fact]
    public void Leave_in_the_next_year_uses_the_days_of_that_year_and_the_rollover_takes_them_off()
    {
        var profile = Profile(annual: 2);
        var request = Take(profile, Annual, new() { [2026] = 2, [2027] = 4 })!;

        Assert.Equal(0, profile.AnnualLeaveBalance);
        Assert.Equal(6, profile.DaysLeftIn(2027, Annual));
        Assert.Null(Take(profile, Annual, new() { [2027] = 6.5m }));

        Assert.True(profile.TryStartYear(2027, 10, 5, NoOthers, 5, Source));
        Assert.Equal(6, profile.AnnualLeaveBalance);

        // Both years get back what they paid. Two days of 2026 carry over
        profile.GiveLeaveBack(request, Source);
        Assert.Equal(12, profile.AnnualLeaveBalance);
        Assert.Equal(2, profile.LastYear!.DaysLeft[LeaveType.Annual]);
    }

    [Theory]
    [InlineData(8, 15)] // 8 left, 5 of them carried over: the 3 days that come back change nothing
    [InlineData(3, 15)] // 3 left and carried over: only 2 more fit below the cap
    [InlineData(0, 13)] // Nothing left: all 3 carry over
    public void Days_that_come_back_to_a_closed_year_respect_the_cap(int left, int expected)
    {
        var profile = Profile(annual: left + 3);
        var request = Take(profile, Annual, new() { [2026] = 3 })!;
        profile.TryStartYear(2027, 10, 5, NoOthers, 5, Source);

        profile.GiveLeaveBack(request, Source);

        Assert.Equal(expected, profile.AnnualLeaveBalance);
    }

    [Fact]
    public void Leave_entered_late_uses_what_was_left_of_the_closed_year()
    {
        var profile = Profile(annual: 4, sick: 1);
        profile.TryStartYear(2027, 10, 5, NoOthers, 5, Source);

        Assert.NotNull(Take(profile, Annual, new() { [2026] = 3 }));
        Assert.Equal(11, profile.AnnualLeaveBalance);
        Assert.Null(Take(profile, Annual, new() { [2026] = 2 }));

        var sick = LeaveTypeDefinition.BuiltIn(new LeavePolicy())[1];
        Assert.NotNull(Take(profile, sick, new() { [2026] = 1 }));
        Assert.Equal(5, profile.SickLeaveBalance);
    }

    [Fact]
    public void A_year_does_not_start_with_fewer_days_than_are_booked()
    {
        var profile = Profile(annual: 1);
        Take(profile, Annual, new() { [2027] = 8 });

        Assert.False(profile.TryStartYear(2027, 6, 5, NoOthers, 5, Source));
        Assert.Equal(2026, profile.BalanceYear);
        Assert.Equal(1, profile.AnnualLeaveBalance);
        Assert.True(profile.TryStartYear(2027, 7, 5, NoOthers, 5, Source));
        Assert.Equal(0, profile.AnnualLeaveBalance);
    }

    [Fact]
    public void Types_of_HR_have_years_too_and_types_without_a_balance_cost_nothing()
    {
        var profile = Profile();
        var request = Take(profile, Study, new() { [2026] = 2, [2027] = 3 })!;
        Assert.Equal(1, profile.OtherLeaveBalances["Study"]);
        Assert.Equal(0, profile.DaysLeftIn(2027, Study));

        profile.TryStartYear(2027, 10, 5, new Dictionary<string, decimal> { ["Study"] = 3 }, 5, Source);
        Assert.Equal(0, profile.OtherLeaveBalances["Study"]);
        profile.GiveLeaveBack(request, Source);
        Assert.Equal(3, profile.OtherLeaveBalances["Study"]);

        var lines = profile.BalanceChanges.Count;
        var unpaid = new LeaveTypeDefinition { Name = "Unpaid", ThaiName = "ลาไม่รับเงิน" };
        profile.GiveLeaveBack(Take(profile, unpaid, new() { [2027] = 200 })!, Source);
        Assert.Equal(lines, profile.BalanceChanges.Count);
        Assert.DoesNotContain("Unpaid", profile.OtherLeaveBalances.Keys);
    }

    [Fact]
    public void The_history_of_a_year_adds_up_to_its_balance()
    {
        var profile = Profile(annual: 0);
        profile.Start(7.5m, 5, NoOthers, Source);
        var request = Take(profile, Annual, new() { [2026] = 1.5m, [2027] = 2 })!;
        profile.TryStartYear(2027, 10, 5, NoOthers, 3, Source);
        profile.SetBalance(LeaveType.Annual, 9, BalanceChangeReason.AdjustedByHr, Source);
        profile.GiveLeaveBack(request, Source);

        decimal Sum(int year, string type) => profile.BalanceChanges
            .Where(change => change.Year == year && change.LeaveType == type).Sum(change => change.Days);
        Assert.Equal(profile.AnnualLeaveBalance, Sum(2027, LeaveType.Annual));
        Assert.Equal(profile.LastYear!.DaysLeft[LeaveType.Annual], Sum(2026, LeaveType.Annual));
        Assert.Equal(profile.SickLeaveBalance, Sum(2027, LeaveType.Sick));
    }

    [Theory]
    [InlineData(1, 10)]
    [InlineData(4, 7.5)]
    [InlineData(6, 6)] // 5.83
    [InlineData(12, 1)] // 0.83
    public void Who_joins_during_the_year_gets_the_months_that_are_left(int month, double expected)
    {
        var joined = new DateTime(2027, month, 15, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal((decimal)expected, new LeavePolicy().AnnualDaysFrom(joined));
        Assert.Equal(10, new LeavePolicy { ProrateFirstYear = false }.AnnualDaysFrom(joined));
    }

    private static EmployeeProfile Profile(decimal annual = 10, decimal sick = 5)
    {
        return new EmployeeProfile { BalanceYear = 2026, AnnualLeaveBalance = annual, SickLeaveBalance = sick };
    }

    private static LeaveRequest? Take(EmployeeProfile profile, LeaveTypeDefinition type, Dictionary<int, decimal> days)
    {
        var charged = profile.ChargeTo(type, days);
        if (!profile.TryTakeLeave(type, charged, Source, out var carriedOver))
        {
            return null;
        }

        var request = new LeaveRequest { LeaveType = type.Name, Days = 0, CarriedOver = carriedOver };
        request.Charge(charged);
        return request;
    }
}
