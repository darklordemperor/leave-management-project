namespace LeaveManagement.Leave.Contracts;

/// <summary>Whether a leave request covers full days or a half day (morning or afternoon).</summary>
public enum HalfDayPart
{
    Full = 0,
    Morning = 1,
    Afternoon = 2
}
