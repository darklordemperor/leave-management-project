namespace LeaveManagement.API.Domain.Entities;

public sealed class EmployeeProfile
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

    public User? User { get; set; }
    public User? Manager { get; set; }
}
