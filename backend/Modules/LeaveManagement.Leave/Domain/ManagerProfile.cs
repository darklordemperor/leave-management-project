namespace LeaveManagement.Leave.Domain;

internal sealed class ManagerProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    /// <summary>How many people of the team may be away on the same day. Null for no limit.</summary>
    public int? MaxAwayPerDay { get; set; }
}
