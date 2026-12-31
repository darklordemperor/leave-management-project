namespace LeaveManagement.Leave.Domain;

internal sealed class ManagerDelegation
{
    public Guid Id { get; set; }
    public Guid ManagerId { get; set; }
    public Guid DelegateManagerId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public DateTime CreatedAt { get; set; }
}
