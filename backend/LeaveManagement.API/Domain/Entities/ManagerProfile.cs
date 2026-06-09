namespace LeaveManagement.API.Domain.Entities;

public sealed class ManagerProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;

    public User? User { get; set; }
}
