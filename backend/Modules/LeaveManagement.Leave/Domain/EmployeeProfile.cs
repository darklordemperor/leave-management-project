using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Leave.Domain;

/// <summary>What is left of a year that is over.</summary>
internal sealed record ClosedLeaveYear(int Year, decimal MaxCarryOverDays, Dictionary<string, decimal> DaysLeft);

/// <summary>
/// The leave of an employee or a manager. The balances are those of <see cref="BalanceYear"/>, until the rollover starts the
/// next year. Leave in a later year uses the days of that year, and leave in the year before what was left of it. Only the
/// methods change balances, because they write the history too.
/// </summary>
internal sealed class EmployeeProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;

    /// <summary>Null for managers and for employees without one. HR decides about their leave.</summary>
    public Guid? ManagerId { get; set; }

    public required int BalanceYear { get; set; }
    public decimal AnnualLeaveBalance { get; set; } = 10m;
    public decimal SickLeaveBalance { get; set; } = 5m;

    /// <summary>The annual days of the balance year, without those that were carried over.</summary>
    public decimal AnnualEntitlement { get; set; } = 10m;

    /// <summary>How many days of the annual balance came from the year before. Leave uses them first, because they expire.</summary>
    public decimal CarriedOverDaysLeft { get; set; }

    /// <summary>The last balance year for which the employee was told that days expire.</summary>
    public int? CarryOverReminderYear { get; set; }

    /// <summary>On which days the employee works, as a <see cref="WorkWeek"/>.</summary>
    public int WorkingDays { get; set; } = WorkWeek.MondayToFriday;

    /// <summary>
    /// Days left of the leave types that HR added, by name. In the same row, so the lock of the profile covers them. A type
    /// that is missing still has its default days.
    /// </summary>
    public Dictionary<string, decimal> OtherLeaveBalances { get; set; } = [];

    /// <summary>The year before the balance year, when a rollover closed it.</summary>
    public ClosedLeaveYear? LastYear { get; set; }

    /// <summary>Days that requests already took from years that have not started, by year and leave type.</summary>
    public Dictionary<int, Dictionary<string, decimal>> TakenAhead { get; set; } = [];

    /// <summary>
    /// Time off for approved overtime that has not expired. In the same row, so the lock of the profile covers it.
    /// </summary>
    public List<CompensatoryDay> CompensatoryDays { get; set; } = [];

    /// <summary>The first day after which some of it is gone, for the job that removes it.</summary>
    public DateOnly? CompensatoryExpiresOn { get; private set; }

    /// <summary>When the account was created. The first year gets only the months from then on.</summary>
    public DateTime JoinedAt { get; set; }

    /// <summary>When the work began, if that was before the account. Only for the years of service.</summary>
    public DateOnly? EmployedSince { get; set; }

    public DateOnly ServiceStart => EmployedSince ?? DateOnly.FromDateTime(JoinedAt);

    /// <summary>When the employment ends. There is no leave after it, and the account closes when it is over.</summary>
    public DateOnly? LastWorkingDay { get; set; }

    public Guid? LastDaySetByUserId { get; set; }

    /// <summary>Who takes over the team of a manager then. Without one HR decides about its leave.</summary>
    public Guid? ReplacementManagerId { get; set; }

    /// <summary>Whether the account was closed since the last working day was set.</summary>
    public bool IsAccountClosed { get; set; }

    /// <summary>Annual days that are gone because the employment ends during the year.</summary>
    public decimal LeavingDaysTaken { get; set; }

    /// <summary>
    /// Annual days that should be gone too, but were used already. HR settles them with the employee, and nothing is taken
    /// from other balances.
    /// </summary>
    public decimal LeavingDaysTooMany { get; set; }

    /// <summary>Only new lines are in here: nobody loads the old ones with the profile.</summary>
    public List<LeaveBalanceChange> BalanceChanges { get; } = [];

    public string FullName => $"{FirstName} {LastName}";

    /// <summary>
    /// The years whose balances pay for the days of a request. A year before the balance year that no rollover closed has no
    /// balance of its own, so the current one pays.
    /// </summary>
    public Dictionary<int, decimal> ChargeTo(LeaveTypeDefinition leaveType, IReadOnlyDictionary<int, decimal> daysByYear)
    {
        return daysByYear
            .GroupBy(
                days => days.Key >= BalanceYear || HasLastYear(days.Key, leaveType.Name) ? days.Key : BalanceYear,
                days => days.Value)
            .ToDictionary(year => year.Key, year => year.Sum());
    }

    /// <summary>
    /// Takes the days, by the years of <see cref="ChargeTo"/>. Returns false when a year has too few. Nothing may be saved
    /// then, because other years may have changed already.
    /// </summary>
    public bool TryTakeLeave(
        LeaveTypeDefinition leaveType,
        IReadOnlyDictionary<int, decimal> chargedDays,
        BalanceChangeSource source,
        out CarriedOverDays? carriedOver)
    {
        carriedOver = null;
        if (leaveType.DefaultDays is not { } defaultDays)
        {
            return true;
        }

        if (!leaveType.IsBuiltIn && chargedDays.ContainsKey(BalanceYear))
        {
            OtherLeaveBalances.TryAdd(leaveType.Name, defaultDays);
        }

        if (leaveType.Name == LeaveType.Annual
            && Math.Min(CarriedOverDaysLeft, chargedDays.GetValueOrDefault(BalanceYear)) is var days and > 0)
        {
            CarriedOverDaysLeft -= days;
            carriedOver = new CarriedOverDays(BalanceYear, days);
        }

        return chargedDays
            .Where(year => year.Value > 0)
            .All(year => DaysLeftIn(year.Key, leaveType) >= year.Value
                         && TryChange(leaveType.Name, year.Key, -year.Value, BalanceChangeReason.LeaveTaken, source));
    }

    /// <summary>
    /// Adds time off for overtime. <see cref="ExpireCompensatoryDays"/> takes what is left of it later.
    /// </summary>
    public void AddCompensatoryDays(Guid overtimeId, decimal days, DateOnly expiresOn, BalanceChangeSource source)
    {
        CompensatoryDays.Add(new CompensatoryDay(overtimeId, expiresOn, days));
        CompensatoryDaysChanged(days, BalanceChangeReason.Overtime, source);
    }

    /// <summary>
    /// Takes time off for overtime, first what expires first. Only what is still there on the last day of the leave counts.
    /// Returns what each overtime request paid, or null when there are too few days.
    /// </summary>
    public Dictionary<Guid, decimal>? TryTakeCompensatoryDays(decimal days, DateOnly lastDay, BalanceChangeSource source)
    {
        var usable = CompensatoryDays
            .Where(day => day.ExpiresOn >= lastDay && day.DaysLeft > 0)
            .OrderBy(day => day.ExpiresOn)
            .ToList();
        if (usable.Sum(day => day.DaysLeft) < days)
        {
            return null;
        }

        var taken = new Dictionary<Guid, decimal>();
        foreach (var day in usable)
        {
            var part = Math.Min(day.DaysLeft, days - taken.Values.Sum());
            if (part > 0)
            {
                taken[day.Id] = part;
                ChangeCompensatoryDay(day.Id, -part);
            }
        }

        CompensatoryDaysChanged(-days, BalanceChangeReason.LeaveTaken, source);
        return taken;
    }

    /// <summary>Takes the time off for overtime that nobody used in time.</summary>
    public void ExpireCompensatoryDays(DateOnly today, BalanceChangeSource source)
    {
        var days = CompensatoryDays.Where(day => day.ExpiresOn < today).Sum(day => day.DaysLeft);
        CompensatoryDays.RemoveAll(day => day.ExpiresOn < today);
        CompensatoryDaysChanged(-days, BalanceChangeReason.OvertimeExpired, source);
    }

    /// <summary>What expires last comes back first. What has expired meanwhile does not come back.</summary>
    private void ReturnCompensatoryDays(
        LeaveRequest request,
        decimal days,
        BalanceChangeReason reason,
        BalanceChangeSource source)
    {
        var expiry = CompensatoryDays.ToDictionary(day => day.Id, day => day.ExpiresOn);
        var returned = 0m;
        foreach (var (id, taken) in request.CompensatoryDays.OrderByDescending(day => expiry.GetValueOrDefault(day.Key)).ToList())
        {
            var part = Math.Min(taken, days);
            days -= part;
            request.CompensatoryDays[id] = taken - part;
            if (expiry.ContainsKey(id))
            {
                ChangeCompensatoryDay(id, part);
                returned += part;
            }
        }

        request.CompensatoryDays = request.CompensatoryDays.Where(day => day.Value > 0).ToDictionary();
        CompensatoryDaysChanged(returned, reason, source);
    }

    private void ChangeCompensatoryDay(Guid id, decimal days)
    {
        var index = CompensatoryDays.FindIndex(day => day.Id == id);
        CompensatoryDays[index] = CompensatoryDays[index] with { DaysLeft = CompensatoryDays[index].DaysLeft + days };
    }

    private void CompensatoryDaysChanged(decimal days, BalanceChangeReason reason, BalanceChangeSource source)
    {
        CompensatoryExpiresOn = CompensatoryDays.Count == 0 ? null : CompensatoryDays.Min(day => day.ExpiresOn);
        AddChange(
            source.At.Year, LeaveType.Compensatory, days, CompensatoryDays.Sum(day => day.DaysLeft), reason, source);
    }

    /// <summary>Gives back all a request cost, to the years that paid for it.</summary>
    public void GiveLeaveBack(LeaveRequest request, BalanceChangeSource source)
    {
        ReturnDays(request, request.ChargedDays(BalanceYear), BalanceChangeReason.LeaveReturned, source);
    }

    /// <summary>Gives back a part of what a request cost, which is cheaper from then on.</summary>
    public void GiveDaysBack(
        LeaveRequest request,
        IReadOnlyDictionary<int, decimal> returned,
        BalanceChangeReason reason,
        BalanceChangeSource source)
    {
        ReturnDays(request, returned, reason, source);
        var charged = request.ChargedDays(BalanceYear).ToDictionary();
        foreach (var (year, days) in returned)
        {
            charged[year] -= days;
        }

        request.Charge(charged);
    }

    private void ReturnDays(
        LeaveRequest request,
        IReadOnlyDictionary<int, decimal> returned,
        BalanceChangeReason reason,
        BalanceChangeSource source)
    {
        if (request.LeaveType == LeaveType.Compensatory)
        {
            ReturnCompensatoryDays(request, returned.Values.Sum(), reason, source);
            return;
        }

        foreach (var (year, days) in returned)
        {
            GiveDaysBack(request.LeaveType, year, days, reason, source);
        }

        // Days of the year before come back last, and expire again when their time is over
        if (request.CarriedOver is { } carriedOver && carriedOver.Year == BalanceYear)
        {
            var kept = Math.Min(
                carriedOver.Days,
                request.ChargedDays(BalanceYear).GetValueOrDefault(BalanceYear) - returned.GetValueOrDefault(BalanceYear));
            CarriedOverDaysLeft = Math.Min(CarriedOverDaysLeft + carriedOver.Days - kept, AnnualLeaveBalance);
            request.CarriedOver = kept > 0 ? carriedOver with { Days = kept } : null;
        }
    }

    public void GiveDaysBack(string leaveType, int year, decimal days, BalanceChangeReason reason, BalanceChangeSource source)
    {
        // Taking the days added the type, unless it has no balance
        var hasBalance = leaveType is LeaveType.Annual or LeaveType.Sick
                         || (year > BalanceYear
                             ? TakenAhead.GetValueOrDefault(year)?.ContainsKey(leaveType) == true
                             : OtherLeaveBalances.ContainsKey(leaveType));
        if (hasBalance && days > 0)
        {
            TryChange(leaveType, year, days, reason, source);
        }
    }

    /// <summary>What a year still has. Years that have not started get the days they will start with.</summary>
    public decimal DaysLeftIn(int year, LeaveTypeDefinition leaveType)
    {
        var name = leaveType.Name;
        if (year > BalanceYear)
        {
            var days = leaveType.DaysFor(this, year);
            return Math.Max(0, (name == LeaveType.Annual ? AnnualDaysUntilLastDay(year, days) : days) - TakenIn(year, name));
        }

        if (year < BalanceYear)
        {
            return HasLastYear(year, name) ? LastYear!.DaysLeft[name] : 0;
        }

        return name switch
        {
            LeaveType.Annual => AnnualLeaveBalance,
            LeaveType.Sick => SickLeaveBalance,
            _ => OtherLeaveBalances.GetValueOrDefault(name, leaveType.DefaultDays ?? 0)
        };
    }

    /// <summary>Sets a balance of the balance year. The days it has already count as the change.</summary>
    public void SetBalance(string leaveType, decimal days, BalanceChangeReason reason, BalanceChangeSource source)
    {
        var before = CurrentBalance(leaveType);
        if (before != days)
        {
            SetCurrentBalance(leaveType, days);
            AddChange(BalanceYear, leaveType, days - before, days, reason, source);
        }
        else if (leaveType is not (LeaveType.Annual or LeaveType.Sick))
        {
            OtherLeaveBalances.TryAdd(leaveType, days);
        }
    }

    /// <summary>The balances of somebody new, as the first lines of the history.</summary>
    public void Start(decimal annual, decimal sick, IReadOnlyDictionary<string, decimal> others, BalanceChangeSource source)
    {
        AnnualLeaveBalance = 0;
        SickLeaveBalance = 0;
        AnnualEntitlement = annual;
        SetBalance(LeaveType.Annual, annual, BalanceChangeReason.Entitlement, source);
        SetBalance(LeaveType.Sick, sick, BalanceChangeReason.Entitlement, source);
        foreach (var (type, days) in others)
        {
            SetBalance(type, days, BalanceChangeReason.Entitlement, source);
        }
    }

    /// <summary>
    /// Closes the balance year and starts a later one. Requests that took days of the new year already keep them. Returns
    /// false and changes nothing when they took more than the year gets.
    /// </summary>
    public bool TryStartYear(
        int year,
        decimal annual,
        decimal sick,
        IReadOnlyDictionary<string, decimal> others,
        decimal maxCarryOverDays,
        BalanceChangeSource source)
    {
        var carriedOver = Math.Min(AnnualLeaveBalance, maxCarryOverDays);
        var newDays = new Dictionary<string, decimal>(others)
        {
            [LeaveType.Annual] = annual,
            [LeaveType.Sick] = sick
        };
        var left = DaysLeftAfterStart(year, newDays, maxCarryOverDays);
        if (left.Values.Any(days => days < 0))
        {
            return false;
        }

        // Leave that was booked before the year started uses the days of the year before first, too
        var carriedOverLeft = Math.Max(0, carriedOver - TakenIn(year, LeaveType.Annual));

        LastYear = new ClosedLeaveYear(BalanceYear, maxCarryOverDays, new Dictionary<string, decimal>(OtherLeaveBalances)
        {
            [LeaveType.Annual] = AnnualLeaveBalance,
            [LeaveType.Sick] = SickLeaveBalance
        });
        BalanceYear = year;
        TakenAhead = TakenAhead.Where(taken => taken.Key > year).ToDictionary();

        foreach (var (type, days) in newDays)
        {
            SetCurrentBalance(type, left[type]);
            if (type == LeaveType.Annual && carriedOver > 0)
            {
                AddChange(year, type, carriedOver, null, BalanceChangeReason.CarriedOver, source);
            }

            AddChange(year, type, days, left[type], BalanceChangeReason.Entitlement, source);
        }

        AnnualEntitlement = annual;
        CarriedOverDaysLeft = carriedOverLeft;
        LeavingDaysTaken = 0;
        LeavingDaysTooMany = 0;
        ProrateUntilLastDay(source);
        return true;
    }

    /// <summary>
    /// What each balance would have after <see cref="TryStartYear"/>. Less than 0 when requests already took more than the
    /// year gets.
    /// </summary>
    public Dictionary<string, decimal> DaysLeftAfterStart(
        int year,
        IReadOnlyDictionary<string, decimal> newDays,
        decimal maxCarryOverDays)
    {
        return newDays.ToDictionary(
            type => type.Key,
            type => type.Value - TakenIn(year, type.Key)
                    + (type.Key == LeaveType.Annual ? Math.Min(AnnualLeaveBalance, maxCarryOverDays) : 0));
    }

    public decimal TakenIn(int year, string leaveType)
    {
        return TakenAhead.GetValueOrDefault(year)?.GetValueOrDefault(leaveType) ?? 0;
    }

    /// <summary>Takes the days of the year before that nobody used in time.</summary>
    public void ExpireCarriedOverDays(BalanceChangeSource source)
    {
        var days = CarriedOverDaysLeft;
        CarriedOverDaysLeft = 0;
        AnnualLeaveBalance -= days;
        AddChange(BalanceYear, LeaveType.Annual, -days, AnnualLeaveBalance, BalanceChangeReason.CarryOverExpired, source);
    }

    /// <summary>
    /// Sets or clears when the employment ends. Takes the annual days of the months after it, and first gives back those an
    /// earlier date took.
    /// </summary>
    public void SetLastWorkingDay(DateOnly? day, BalanceChangeSource source)
    {
        AnnualLeaveBalance += LeavingDaysTaken;
        AddChange(
            BalanceYear, LeaveType.Annual, LeavingDaysTaken, AnnualLeaveBalance, BalanceChangeReason.LastDayChanged, source);
        LeavingDaysTaken = 0;
        LeavingDaysTooMany = 0;
        LastWorkingDay = day;
        LastDaySetByUserId = day is null ? null : source.ActorUserId;
        ReplacementManagerId = null;
        IsAccountClosed = false;
        ProrateUntilLastDay(source);
    }

    private void ProrateUntilLastDay(BalanceChangeSource source)
    {
        LeavingDaysTooMany = AnnualEntitlement - AnnualDaysUntilLastDay(BalanceYear, AnnualEntitlement);
        TakeLeavingDays(source);
    }

    /// <summary>
    /// The part of a year until the last working day. Its month counts, like the month of joining, and the result is rounded
    /// up to half a day.
    /// </summary>
    private decimal AnnualDaysUntilLastDay(int year, decimal days)
    {
        if (LastWorkingDay is not { } lastDay || lastDay.Year > year)
        {
            return days;
        }

        var firstMonth = JoinedAt.Year == year ? JoinedAt.Month : 1;
        var months = lastDay.Year < year ? 0 : Math.Max(0, lastDay.Month - firstMonth + 1);
        return Math.Ceiling(days * months / (13 - firstMonth) * 2m) / 2m;
    }

    private void TakeLeavingDays(BalanceChangeSource source)
    {
        var days = Math.Min(LeavingDaysTooMany, AnnualLeaveBalance);
        if (days > 0)
        {
            LeavingDaysTooMany -= days;
            LeavingDaysTaken += days;
            SetCurrentBalance(LeaveType.Annual, AnnualLeaveBalance - days);
            AddChange(BalanceYear, LeaveType.Annual, -days, AnnualLeaveBalance, BalanceChangeReason.LastDayChanged, source);
        }
    }

    private bool TryChange(string leaveType, int year, decimal days, BalanceChangeReason reason, BalanceChangeSource source)
    {
        if (year > BalanceYear)
        {
            if (!TakenAhead.TryGetValue(year, out var taken))
            {
                TakenAhead[year] = taken = [];
            }

            taken[leaveType] = Math.Max(0, taken.GetValueOrDefault(leaveType) - days);
            AddChange(year, leaveType, days, null, reason, source);
            return true;
        }

        if (year < BalanceYear)
        {
            return !HasLastYear(year, leaveType) || TryChangeLastYear(leaveType, days, reason, source);
        }

        var left = CurrentBalance(leaveType) + days;
        if (left < 0)
        {
            return false;
        }

        if (reason == BalanceChangeReason.CarriedOver)
        {
            CarriedOverDaysLeft = Math.Max(0, CarriedOverDaysLeft + days);
        }

        SetCurrentBalance(leaveType, left);
        AddChange(year, leaveType, days, left, reason, source);
        if (leaveType == LeaveType.Annual && days > 0)
        {
            TakeLeavingDays(source);
        }

        return true;
    }

    /// <summary>The days that were carried over follow, so nobody gets more than the cap or loses what it allows.</summary>
    private bool TryChangeLastYear(string leaveType, decimal days, BalanceChangeReason reason, BalanceChangeSource source)
    {
        var before = LastYear!.DaysLeft[leaveType];
        var left = before + days;
        if (left < 0)
        {
            return false;
        }

        LastYear.DaysLeft[leaveType] = left;
        AddChange(LastYear.Year, leaveType, days, left, reason, source);
        var carriedOver = leaveType == LeaveType.Annual
            ? Math.Min(left, LastYear.MaxCarryOverDays) - Math.Min(before, LastYear.MaxCarryOverDays)
            : 0;
        return carriedOver == 0
               || TryChange(leaveType, BalanceYear, carriedOver, BalanceChangeReason.CarriedOver, source);
    }

    private bool HasLastYear(int year, string leaveType)
    {
        return LastYear?.Year == year && LastYear.DaysLeft.ContainsKey(leaveType);
    }

    private decimal CurrentBalance(string leaveType) => leaveType switch
    {
        LeaveType.Annual => AnnualLeaveBalance,
        LeaveType.Sick => SickLeaveBalance,
        _ => OtherLeaveBalances.GetValueOrDefault(leaveType)
    };

    private void SetCurrentBalance(string leaveType, decimal days)
    {
        switch (leaveType)
        {
            case LeaveType.Annual:
                AnnualLeaveBalance = days;
                CarriedOverDaysLeft = Math.Min(CarriedOverDaysLeft, days);
                break;
            case LeaveType.Sick:
                SickLeaveBalance = days;
                break;
            default:
                OtherLeaveBalances[leaveType] = days;
                break;
        }
    }

    private void AddChange(
        int year,
        string leaveType,
        decimal days,
        decimal? daysLeft,
        BalanceChangeReason reason,
        BalanceChangeSource source)
    {
        if (days == 0)
        {
            return;
        }

        BalanceChanges.Add(new LeaveBalanceChange
        {
            EmployeeProfileId = Id,
            Year = year,
            LeaveType = leaveType,
            Days = days,
            DaysLeft = daysLeft,
            Reason = reason,
            LeaveRequestId = source.LeaveRequestId,
            ActorUserId = source.ActorUserId,
            CreatedAt = source.At
        });
    }
}
