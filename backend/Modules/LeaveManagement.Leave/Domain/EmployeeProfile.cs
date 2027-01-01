using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Leave.Domain;

internal sealed class EmployeeProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public Guid? ManagerId { get; set; }
    public decimal AnnualLeaveBalance { get; set; } = 10m;
    public decimal SickLeaveBalance { get; set; } = 5m;

    /// <summary>
    /// Days left of the leave types that HR added, by name. In the same row, so the lock of the profile covers them. A type
    /// that is missing still has its default days.
    /// </summary>
    public Dictionary<string, decimal> OtherLeaveBalances { get; set; } = [];

    public DateTime JoinedAt { get; set; }

    public string FullName => $"{FirstName} {LastName}";

    /// <summary>Takes the days from the balance, or returns false and changes nothing when there are too few.</summary>
    public bool TryTakeLeave(LeaveTypeDefinition leaveType, decimal days)
    {
        switch (leaveType.Name)
        {
            case LeaveType.Annual when AnnualLeaveBalance >= days:
                AnnualLeaveBalance -= days;
                return true;
            case LeaveType.Sick when SickLeaveBalance >= days:
                SickLeaveBalance -= days;
                return true;
            case LeaveType.Annual or LeaveType.Sick:
                return false;
        }

        if (leaveType.DefaultDays is not { } defaultDays)
        {
            return true;
        }

        var left = OtherLeaveBalances.GetValueOrDefault(leaveType.Name, defaultDays);
        if (left < days)
        {
            return false;
        }

        OtherLeaveBalances[leaveType.Name] = left - days;
        return true;
    }

    public void GiveLeaveBack(string leaveType, decimal days)
    {
        switch (leaveType)
        {
            case LeaveType.Annual:
                AnnualLeaveBalance += days;
                break;
            case LeaveType.Sick:
                SickLeaveBalance += days;
                break;
            // Taking the leave added the type, unless it has no balance
            case var other when OtherLeaveBalances.TryGetValue(other, out var left):
                OtherLeaveBalances[other] = left + days;
                break;
        }
    }
}
