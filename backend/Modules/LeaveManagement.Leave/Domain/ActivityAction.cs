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
    CancellationDeclined = 12
}
