namespace LeaveManagement.Shared.Api;

/// <summary>
/// Consistent API response envelope for successful and failed requests.
/// </summary>
/// <typeparam name="T">Response data type.</typeparam>
public sealed record ApiResponse<T>(bool Success, T? Data, string? Message, string? Code)
{
    public static ApiResponse<T> Ok(T? data, string? message = null)
    {
        return new ApiResponse<T>(true, data, message, null);
    }

    public static ApiResponse<T> Fail(string message, string code)
    {
        return new ApiResponse<T>(false, default, message, code);
    }
}
