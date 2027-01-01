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

    /// <summary>
    /// Days left of the leave types that HR added, by name. In the same row, so the lock of the profile covers them. A type
    /// that is missing still has its default days.
    /// </summary>
    public Dictionary<string, decimal> OtherLeaveBalances { get; set; } = [];

    /// <summary>The year before the balance year, when a rollover closed it.</summary>
    public ClosedLeaveYear? LastYear { get; set; }

    /// <summary>Days that requests already took from years that have not started, by year and leave type.</summary>
    public Dictionary<int, Dictionary<string, decimal>> TakenAhead { get; set; } = [];

    public DateTime JoinedAt { get; set; }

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
        BalanceChangeSource source)
    {
        if (leaveType.DefaultDays is not { } defaultDays)
        {
            return true;
        }

        if (!leaveType.IsBuiltIn && chargedDays.ContainsKey(BalanceYear))
        {
            OtherLeaveBalances.TryAdd(leaveType.Name, defaultDays);
        }

        return chargedDays
            .Where(year => year.Value > 0)
            .All(year => DaysLeftIn(year.Key, leaveType) >= year.Value
                         && TryChange(leaveType.Name, year.Key, -year.Value, BalanceChangeReason.LeaveTaken, source));
    }

    /// <summary>Gives back all a request cost, to the years that paid for it.</summary>
    public void GiveLeaveBack(LeaveRequest request, BalanceChangeSource source)
    {
        foreach (var (year, days) in request.ChargedDays(BalanceYear))
        {
            GiveDaysBack(request.LeaveType, year, days, BalanceChangeReason.LeaveReturned, source);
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

    /// <summary>What a year still has. Years that have not started get the default days of the type.</summary>
    public decimal DaysLeftIn(int year, LeaveTypeDefinition leaveType)
    {
        var name = leaveType.Name;
        if (year > BalanceYear)
        {
            return Math.Max(0, (leaveType.DefaultDays ?? 0) - TakenIn(year, name));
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
        var left = newDays.ToDictionary(
            type => type.Key,
            type => type.Value - TakenIn(year, type.Key) + (type.Key == LeaveType.Annual ? carriedOver : 0));
        if (left.Values.Any(days => days < 0))
        {
            return false;
        }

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

        return true;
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

        SetCurrentBalance(leaveType, left);
        AddChange(year, leaveType, days, left, reason, source);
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

    private decimal TakenIn(int year, string leaveType)
    {
        return TakenAhead.GetValueOrDefault(year)?.GetValueOrDefault(leaveType) ?? 0;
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
