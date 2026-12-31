namespace LeaveManagement.Leave.Domain;

internal sealed class YearlyRollover
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public decimal AnnualEntitlement { get; set; }
    public decimal SickEntitlement { get; set; }
    public decimal MaxCarryOverDays { get; set; }
    public int EmployeesUpdated { get; set; }
    public Guid ExecutedByUserId { get; set; }
    public DateTime ExecutedAt { get; set; }
}
