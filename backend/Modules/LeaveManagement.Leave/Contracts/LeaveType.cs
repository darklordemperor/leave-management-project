namespace LeaveManagement.Leave.Contracts;

/// <summary>
/// The names of the built-in leave types, which follow the leave policy. HR can add others, so a leave type is a text
/// everywhere.
/// </summary>
public static class LeaveType
{
    public const string Annual = "Annual";
    public const string Sick = "Sick";
    public const string Personal = "Personal";

    /// <summary>Time off for overtime. It has no days of a year: every approved overtime request adds some that expire.</summary>
    public const string Compensatory = "Compensatory";
}
