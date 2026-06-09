namespace LeaveManagement.API.LeaveRequests;

public enum LeaveOperationStatus
{
    Success,
    Conflict,
    Unprocessable,
    Forbidden,
    NotFound,
    BadRequest
}

public sealed record LeaveOperationResult(LeaveOperationStatus Status, string? Message = null)
{
    public static LeaveOperationResult Success() => new(LeaveOperationStatus.Success);
    public static LeaveOperationResult Conflict(string message) => new(LeaveOperationStatus.Conflict, message);
    public static LeaveOperationResult Forbidden() => new(LeaveOperationStatus.Forbidden);
    public static LeaveOperationResult NotFound() => new(LeaveOperationStatus.NotFound);
}

public sealed record LeaveOperationResult<T>(LeaveOperationStatus Status, T? Value = default, string? Message = null)
{
    public static LeaveOperationResult<T> Success(T value) => new(LeaveOperationStatus.Success, value);
    public static LeaveOperationResult<T> Conflict(string message) => new(LeaveOperationStatus.Conflict, Message: message);
    public static LeaveOperationResult<T> Unprocessable(string message) => new(LeaveOperationStatus.Unprocessable, Message: message);
    public static LeaveOperationResult<T> Forbidden() => new(LeaveOperationStatus.Forbidden);
    public static LeaveOperationResult<T> NotFound() => new(LeaveOperationStatus.NotFound);
    public static LeaveOperationResult<T> BadRequest(string message) => new(LeaveOperationStatus.BadRequest, Message: message);
}
