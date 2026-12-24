namespace LeaveManagement.Shared.Api;

public static class ApiResults
{
    public static IResult Ok<T>(T? data, string? message = null)
    {
        return Results.Ok(ApiResponse<T>.Ok(data, message));
    }

    public static IResult Created<T>(string location, T data)
    {
        return Results.Created(location, ApiResponse<T>.Ok(data));
    }

    public static IResult NoData(string? message = null)
    {
        return Results.Ok(ApiResponse<object>.Ok(null, message));
    }

    public static IResult Error(int statusCode, string message, string code)
    {
        return Results.Json(ApiResponse<object>.Fail(message, code), statusCode: statusCode);
    }

    public static IResult BadRequest(string message, string code)
    {
        return Error(StatusCodes.Status400BadRequest, message, code);
    }

    public static IResult InvalidPage()
    {
        return BadRequest($"Limit must be 1 to {PageRequest.MaxLimit}, and cursor the nextCursor of a page", "INVALID_PAGE");
    }

    public static IResult Unauthorized(string message = "Unauthorized", string code = "UNAUTHORIZED")
    {
        return Error(StatusCodes.Status401Unauthorized, message, code);
    }

    public static IResult Forbidden(string message = "Forbidden", string code = "FORBIDDEN")
    {
        return Error(StatusCodes.Status403Forbidden, message, code);
    }

    public static IResult NotFound(string message = "Resource not found", string code = "NOT_FOUND")
    {
        return Error(StatusCodes.Status404NotFound, message, code);
    }

    public static IResult Conflict(string message, string code)
    {
        return Error(StatusCodes.Status409Conflict, message, code);
    }

    public static IResult Unprocessable(string message, string code)
    {
        return Error(StatusCodes.Status422UnprocessableEntity, message, code);
    }
}
