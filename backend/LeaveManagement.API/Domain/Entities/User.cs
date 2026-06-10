using LeaveManagement.API.Domain.Enums;

namespace LeaveManagement.API.Domain.Entities;

public sealed class User
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public string? RegisterKey { get; set; }
    public DateTime CreatedAt { get; set; }

    public EmployeeProfile? EmployeeProfile { get; set; }
    public ManagerProfile? ManagerProfile { get; set; }
    public ICollection<EmployeeProfile> ManagedEmployees { get; set; } = [];
    public ICollection<LeaveRequest> LeaveRequests { get; set; } = [];
    public ICollection<Notification> Notifications { get; set; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
    public ICollection<ActivityLog> ActivityLogs { get; set; } = [];
}
