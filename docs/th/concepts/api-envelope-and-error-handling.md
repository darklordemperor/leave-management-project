# โครงสร้างผลลัพธ์ API และการจัดการข้อผิดพลาด (API Envelope and Error Handling)

[README](../../../README.th.md#รายการ-api-endpoints) · [คู่มือฉบับเดินเรื่อง](../concepts.md#ขั้นตอนที่-1-การสมัครสมาชิกและเข้าสู่ระบบ) · สถาปัตยกรรมระบบ

## ทุก Endpoint ส่งคืน JSON รูปแบบเดียวกันได้อย่างไร แม้ในกรณีที่เกิดข้อผิดพลาดไม่คาดคิด?

หาก Endpoint หนึ่งตอบกลับเป็น `{ "error": "bad" }` อีกตัวส่งคืนข้อความธรรมดา และเมื่อเกิด Exception แล้วส่ง Stack Trace แบบ HTML กลับมา ฝั่ง Angular จะต้องเขียนโค้ดดักจับหลายรูปแบบ และอาจเผลอเปิดเผยข้อมูลภายในเซิร์ฟเวอร์ให้ผู้ใช้เห็น

ทุกคำตอบ HTTP จาก API นี้ (รวมถึงหน้าข้อผิดพลาด `429` และ `503` จาก Nginx) ใช้รูปแบบ JSON Envelope มาตรฐานเดียวกันทั้งหมด:

```json
{ "success": true, "data": { }, "message": null, "code": null }
```

Endpoint ปกติสร้างผลลัพธ์นี้ผ่าน `ApiResults` ส่วน `GlobalExceptionHandlingMiddleware` จะดักจับ Exception ที่หลุดออกมาแล้วแปลงให้เป็น Envelope รูปแบบเดียวกันโดยไม่เปิดเผยรายละเอียดภายใน

```mermaid
flowchart TD
    Req["HTTP Request"] --> MW["GlobalExceptionHandlingMiddleware"]
    MW --> Endpoint["Minimal API Endpoint"]
    Endpoint -->|สำเร็จหรือ Domain Error| ApiResults["ApiResults.Ok / Conflict / BadRequest\n{ success, data, message, code }"]
    Endpoint -->|BadHttpRequestException| BadReq["400 BAD_REQUEST\n(ข้อความที่ปลอดภัย)"]
    Endpoint -->|RequestAborted| Rethrow["โยน OperationCanceledException ต่อ"]
    Endpoint -->|Unhandled Exception| Unhandled["บันทึก Log Error +\n500 UNHANDLED_EXCEPTION"]
```

## การทำงานในโปรเจกต์นี้

[GlobalExceptionHandlingMiddleware.cs · L5–46](../../../backend/Modules/LeaveManagement.Shared/Api/GlobalExceptionHandlingMiddleware.cs#L5-L46)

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

Middleware แยกจัดการ 3 กรณีอย่างชัดเจน:
1. `BadHttpRequestException` (จากการแปลง JSON หรือการตรวจสอบข้อมูลใน `AuthService`) แปลงเป็น HTTP `400` พร้อมโค้ด `BAD_REQUEST`
2. การยกเลิกการเชื่อมต่อของฝั่ง Client (`OperationCanceledException` เมื่อ `RequestAborted` เป็นจริง) จะถูกโยนต่อเพื่อไม่ให้บันทึกเป็นข้อผิดพลาดของเซิร์ฟเวอร์
3. Exception อื่นทั้งหมดจะถูกบันทึก Log ละเอียดฝั่งเซิร์ฟเวอร์ และตอบกลับผู้ใช้ด้วย `500 UNHANDLED_EXCEPTION` แบบกลาง ๆ

[LeaveRequestEndpoints.cs · L172–205](../../../backend/Modules/LeaveManagement.Leave/LeaveRequestEndpoints.cs#L172-L205)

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

Domain Service ส่งคืนผลลัพธ์แบบมีชนิดข้อมูล (`LeaveOperationResult`) แทนการโยน Exception สำหรับเงื่อนไขทางธุรกิจที่คาดการณ์ได้ จากนั้น Endpoint แปลงเป็นสถานะ HTTP (`400`, `403`, `404`, `409`, `422`) พร้อม `code` ที่ฝั่ง `LeaveRequestStore.mapError` นำไปแสดงเป็นข้อความที่ผู้ใช้เข้าใจง่าย

## จะเกิดอะไรขึ้นเมื่อเกิดข้อผิดพลาด?

- **Response เริ่มส่งออกไปแล้ว**: หากเกิดข้อผิดพลาดหลังส่ง Header ออกไปแล้ว (`context.Response.HasStarted`) Middleware จะหยุดเขียนเพื่อไม่ให้ข้อมูลใน Response เสียหาย
- **ข้อผิดพลาดระดับ Nginx**: เมื่อเกิน Rate Limit (`429`) หรือ Backend ทั้งสองตัวล่ม (`502`/`504`) ไฟล์ `frontend/nginx.conf.template` จะส่งคืน JSON Envelope รูปแบบเดียวกัน (`TOO_MANY_REQUESTS` หรือ `SERVICE_UNAVAILABLE`)

## วิธีตรวจสอบ

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~GlobalExceptionHandlingMiddlewareTests"
```

ผลลัพธ์ที่คาดหวัง: Unit test ผ่านทั้งหมด ยืนยันรูปแบบ JSON ของ `400 BAD_REQUEST` และ `500 UNHANDLED_EXCEPTION`

หัวข้อที่เกี่ยวข้อง · [Nginx Reverse Proxy และการจำกัดอัตราคำขอ](nginx-proxy-and-rate-limiting.md) · [Angular Signals Stores](angular-signals-stores.md)

---

ก่อนหน้า · [ขอบเขตและสัญญาของโมดูล](module-contracts-and-boundaries.md) · ถัดไป · [การแฮชรหัสผ่านและการสมัครสมาชิก](password-hashing-and-registration.md)
