namespace LeaveManagement.Leave.Domain;

internal enum ActivityAction
{
    LeaveRequested = 0,
    LeaveApproved = 1,
    LeaveRejected = 2,
    LeaveUpdated = 3,
    LeaveCancelled = 4,
    LeaveExpired = 5,
    EmployeeManagerChanged = 6,
    EmployeeBalanceAdjusted = 7,
    YearlyRolloverCompleted = 8,
    UserDeactivated = 9,
    UserReactivated = 10,
    CancellationRequested = 11,
    CancellationDeclined = 12,
    /// <summary>HR entered leave for an employee.</summary>
    LeaveRecorded = 13,
    ProfileChanged = 14,
    /// <summary>The leave policy, a leave type, or a public holiday.</summary>
    SettingsChanged = 15,
    LeaveDaysReturned = 16,
    UserRoleChanged = 17,
    LastWorkingDayChanged = 18,
    /// <summary>The manager approved long leave, and HR has to approve it too.</summary>
    LeaveForwardedToHr = 19,
    OvertimeRequested = 20,
    OvertimeApproved = 21,
    OvertimeRejected = 22,
    OvertimeCancelled = 23
}
