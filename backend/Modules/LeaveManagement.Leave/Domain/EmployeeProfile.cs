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
    public int AnnualLeaveBalance { get; set; } = 10;
    public int SickLeaveBalance { get; set; } = 5;
    public DateTime JoinedAt { get; set; }

    public string FullName => $"{FirstName} {LastName}";

    /// <summary>Takes the days from the balance, or returns false and changes nothing when there are too few.</summary>
    public bool TryTakeLeave(LeaveType leaveType, int days)
    {
        switch (leaveType)
        {
            case LeaveType.Annual when AnnualLeaveBalance >= days:
                AnnualLeaveBalance -= days;
                return true;
            case LeaveType.Sick when SickLeaveBalance >= days:
                SickLeaveBalance -= days;
                return true;
            case LeaveType.Personal:
                return true;
            default:
                return false;
        }
    }

    public void GiveLeaveBack(LeaveType leaveType, int days)
    {
        switch (leaveType)
        {
            case LeaveType.Annual:
                AnnualLeaveBalance += days;
                break;
            case LeaveType.Sick:
                SickLeaveBalance += days;
                break;
        }
    }
}
