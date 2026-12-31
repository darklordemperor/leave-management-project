# API Envelope and Error Handling

[README](../../README.md#api-endpoints) · [Guide](../concepts.md#step-1-registration-and-login) · Architecture

## How does every endpoint return a predictable JSON shape even when an unhandled error occurs?

If one endpoint returns `{ "error": "bad" }`, another returns plain text, and an unhandled exception dumps an HTML stack trace, the Angular frontend has to write fragile parsing logic for every call—and internal stack traces could leak to browsers.

Every HTTP response from this API (and even Nginx's `429` and `503` error pages) uses one consistent JSON envelope:

```json
{ "success": true, "data": { }, "message": null, "code": null }
```

Normal endpoints construct this shape through `ApiResults`, and `GlobalExceptionHandlingMiddleware` catches any uncaught exception to emit the exact same envelope without exposing internals.

```mermaid
flowchart TD
    Req["HTTP Request"] --> MW["GlobalExceptionHandlingMiddleware"]
    MW --> Endpoint["Minimal API Endpoint"]
    Endpoint -->|Normal or domain error| ApiResults["ApiResults.Ok / Conflict / BadRequest\n{ success, data, message, code }"]
    Endpoint -->|BadHttpRequestException| BadReq["400 BAD_REQUEST\n(safe message)"]
    Endpoint -->|RequestAborted| Rethrow["Rethrow OperationCanceledException"]
    Endpoint -->|Unhandled Exception| Unhandled["Log Error +\n500 UNHANDLED_EXCEPTION"]
```

## How the project implements it

[GlobalExceptionHandlingMiddleware.cs · L5–46](../../backend/Modules/LeaveManagement.Shared/Api/GlobalExceptionHandlingMiddleware.cs#L5-L46)

```csharp
public sealed class GlobalExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BadHttpRequestException ex)
        {
            await WriteErrorAsync(context, HttpStatusCode.BadRequest, ex.Message, "BAD_REQUEST");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled API exception.");
            await WriteErrorAsync(
                context,
                HttpStatusCode.InternalServerError,
                "An unexpected error occurred.",
                "UNHANDLED_EXCEPTION");
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, HttpStatusCode statusCode, string message, string code)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = (int)statusCode;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(message, code));
    }
}
```

The middleware distinguishes three cases:
1. `BadHttpRequestException` (thrown by ASP.NET Core JSON binding or `AuthService` validation) becomes HTTP `400` with code `BAD_REQUEST`.
2. Client disconnects (`OperationCanceledException` when `context.RequestAborted` is set) are rethrown so they are not logged as server bugs.
3. All other exceptions are logged with full detail on the server, while the client receives a generic `500 UNHANDLED_EXCEPTION`.

[LeaveRequestEndpoints.cs · L172–205](../../backend/Modules/LeaveManagement.Leave/LeaveRequestEndpoints.cs#L172-L205)

```csharp
    private static IResult ToErrorResult(LeaveOperationStatus status, string? reason)
    {
        var message = reason ?? "Leave request operation failed";
        return status switch
        {
            LeaveOperationStatus.Conflict => ApiResults.Conflict(message, ToErrorCode(message)),
            LeaveOperationStatus.Unprocessable => ApiResults.Unprocessable(message, ToErrorCode(message)),
            LeaveOperationStatus.Forbidden => ApiResults.Forbidden(),
            LeaveOperationStatus.NotFound => ApiResults.NotFound(),
            _ => ApiResults.BadRequest(message, ToErrorCode(message))
        };
    }

    private static string ToErrorCode(string message)
    {
        return message switch
        {
            "Duplicate request for same leave period" => "DUPLICATE_REQUEST",
            "Overlapping request exists" => "OVERLAPPING_REQUEST",
            "Insufficient leave balance" => "INSUFFICIENT_BALANCE",
            "Concurrent modification, please retry" => "CONCURRENT_MODIFICATION",
            "Request cannot be updated in current state" => "INVALID_STATE",
            "Request cannot be cancelled in current state" => "INVALID_STATE",
            "Request cannot be approved in current state" => "INVALID_STATE",
            "Request cannot be rejected in current state" => "INVALID_STATE",
            "Invalid leave type" => "INVALID_LEAVE_TYPE",
            "End date must be on or after start date" => "INVALID_DATE_RANGE",
            _ when message.StartsWith(LeaveRequestService.TeamDayFull, StringComparison.Ordinal) => "TEAM_DAY_FULL",
            _ when message == LeaveRequestService.InvalidReason => "INVALID_REASON",
            _ => "LEAVE_REQUEST_ERROR"
        };
    }
```

Domain services return typed `LeaveOperationResult` values instead of throwing exceptions for expected business rejections. Endpoints translate those into HTTP status codes (`400`, `403`, `404`, `409`, `422`) paired with machine-readable error `code` strings that `LeaveRequestStore.mapError` maps to friendly UI messages.

## What happens when it fails?

- **Response already started**: If an error occurs after headers have begun streaming (`context.Response.HasStarted`), the middleware exits without corrupting the response body.
- **Nginx proxy errors**: When rate limits trip (`429`) or both backend replicas are down (`502`/`504`), `frontend/nginx.conf.template` returns matching `{ "success": false, "data": null, "message": "...", "code": "TOO_MANY_REQUESTS" | "SERVICE_UNAVAILABLE" }` JSON payloads.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~GlobalExceptionHandlingMiddlewareTests"
```

Expected result: Unit tests pass verifying `400 BAD_REQUEST` and `500 UNHANDLED_EXCEPTION` JSON envelopes.

Related · [Nginx Proxy and Rate Limiting](nginx-proxy-and-rate-limiting.md) · [Angular Signals Stores](angular-signals-stores.md)

---

Previous · [Module Contracts and Boundaries](module-contracts-and-boundaries.md) · Next · [Password Hashing and Registration](password-hashing-and-registration.md)
