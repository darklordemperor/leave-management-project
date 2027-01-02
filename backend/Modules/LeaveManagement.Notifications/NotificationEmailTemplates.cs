using System.Globalization;
using System.Net;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Notifications;

/// <summary>Renders localized (EN/TH) plain-text and HTML notification emails.</summary>
internal static class NotificationEmailTemplates
{
    public static string NormalizeLanguage(string? language)
    {
        return string.Equals(language?.Trim(), "th", StringComparison.OrdinalIgnoreCase) ? "th" : "en";
    }

    public static (string Subject, string PlainText, string Html)? Render(LeaveEvent leaveEvent, string? language)
    {
        var lang = NormalizeLanguage(language);
        var start = leaveEvent.StartDate.ToString("yyyy-MM-dd");
        var end = leaveEvent.EndDate.ToString("yyyy-MM-dd");

        return lang == "th"
            ? RenderThai(leaveEvent, start, end)
            : RenderEnglish(leaveEvent, start, end);
    }

    public static (string Subject, string PlainText, string Html) RenderPasswordReset(
        string link,
        int validMinutes,
        string? language)
    {
        var href = WebUtility.HtmlEncode(link);
        return NormalizeLanguage(language) == "th"
            ? Build(
                "ตั้งรหัสผ่านใหม่",
                $"เปิดลิงก์นี้เพื่อตั้งรหัสผ่านใหม่ ลิงก์ใช้ได้ครั้งเดียวภายใน {validMinutes} นาที:\n\n{link}\n\nหากคุณไม่ได้ขอ ไม่ต้องทำอะไร รหัสผ่านเดิมยังใช้ได้",
                "บัญชีผู้ใช้",
                "#1d4ed8",
                $"<a href=\"{href}\">ตั้งรหัสผ่านใหม่</a><br/><br/>ลิงก์ใช้ได้ครั้งเดียวภายใน {validMinutes} นาที หากคุณไม่ได้ขอ ไม่ต้องทำอะไร รหัสผ่านเดิมยังใช้ได้",
                "ระบบจัดการวันลาพนักงาน")
            : Build(
                "Choose a New Password",
                $"Open this link to choose a new password. It works once and for {validMinutes} minutes:\n\n{link}\n\nIf you did not ask for this, do nothing. Your password stays as it is.",
                "Account",
                "#1d4ed8",
                $"<a href=\"{href}\">Choose a new password</a><br/><br/>The link works once and for {validMinutes} minutes. If you did not ask for this, do nothing. Your password stays as it is.",
                "Employee Leave Management System");
    }

    public static (string Subject, string PlainText, string Html) RenderEmailCode(
        string code,
        int validMinutes,
        string? language)
    {
        return NormalizeLanguage(language) == "th"
            ? Build(
                "ยืนยันอีเมลของคุณ",
                $"รหัสยืนยันคือ {code} กรอกในการตั้งค่าบัญชีภายใน {validMinutes} นาที\n\nหากคุณไม่ได้ขอ ไม่ต้องทำอะไร",
                "บัญชีผู้ใช้",
                "#1d4ed8",
                $"รหัสยืนยันคือ <strong>{code}</strong><br/><br/>กรอกในการตั้งค่าบัญชีภายใน {validMinutes} นาที หากคุณไม่ได้ขอ ไม่ต้องทำอะไร",
                "ระบบจัดการวันลาพนักงาน")
            : Build(
                "Confirm Your Email Address",
                $"Your code is {code}. Enter it in your account settings within {validMinutes} minutes.\n\nIf you did not ask for this, do nothing.",
                "Account",
                "#1d4ed8",
                $"Your code is <strong>{code}</strong><br/><br/>Enter it in your account settings within {validMinutes} minutes. If you did not ask for this, do nothing.",
                "Employee Leave Management System");
    }

    private static (string Subject, string PlainText, string Html)? RenderEnglish(
        LeaveEvent leaveEvent,
        string start,
        string end)
    {
        var period = $"{start} to {end}";
        var returned = (leaveEvent.ReturnedDays ?? 0).ToString("0.#", CultureInfo.InvariantCulture);
        var carriedOver = (leaveEvent.CarriedOverDays ?? 0).ToString("0.#", CultureInfo.InvariantCulture);
        var overtime = (leaveEvent.OvertimeDays ?? 0).ToString("0.#", CultureInfo.InvariantCulture);
        return leaveEvent.Type switch
        {
            LeaveEventType.Approved => Build(
                "Leave Request Approved",
                $"Your leave request from {period} has been approved.",
                "Approved",
                "#15803d",
                $"Your leave request from <strong>{WebUtility.HtmlEncode(period)}</strong> has been approved.",
                "Employee Leave Management System"),
            LeaveEventType.Rejected => Build(
                "Leave Request Rejected",
                $"Your leave request from {period} was rejected: {leaveEvent.RejectionReason}",
                "Rejected",
                "#b91c1c",
                $"Your leave request from <strong>{WebUtility.HtmlEncode(period)}</strong> was rejected.<br/><br/><strong>Reason:</strong> {WebUtility.HtmlEncode(leaveEvent.RejectionReason ?? string.Empty)}",
                "Employee Leave Management System"),
            LeaveEventType.Expired => Build(
                "Leave Request Expired",
                $"Your leave request from {period} has expired after {leaveEvent.ExpiryDays} days without a response.",
                "Expired",
                "#b45309",
                $"Your leave request from <strong>{WebUtility.HtmlEncode(period)}</strong> has expired after {leaveEvent.ExpiryDays} days without a response. Your leave balance has been restored.",
                "Employee Leave Management System"),
            LeaveEventType.Reminder => Build(
                "Pending Leave Request Reminder",
                $"Reminder: a pending {leaveEvent.LeaveType} leave request from {period} is waiting for your review.",
                "Action Required",
                "#1d4ed8",
                $"Reminder: a pending <strong>{WebUtility.HtmlEncode(leaveEvent.LeaveType)}</strong> request from <strong>{WebUtility.HtmlEncode(period)}</strong> is waiting for your review.",
                "Employee Leave Management System"),
            LeaveEventType.CancellationRequested => Build(
                "Request to Cancel Approved Leave",
                $"An employee asks to cancel approved {leaveEvent.LeaveType} leave from {period}.",
                "Action Required",
                "#1d4ed8",
                $"An employee asks to cancel approved <strong>{WebUtility.HtmlEncode(leaveEvent.LeaveType)}</strong> leave from <strong>{WebUtility.HtmlEncode(period)}</strong>. It stays approved until you decide.",
                "Employee Leave Management System"),
            LeaveEventType.CancellationApproved => Build(
                "Approved Leave Cancelled",
                $"Your approved leave from {period} has been cancelled, as you asked.",
                "Cancelled",
                "#15803d",
                $"Your approved leave from <strong>{WebUtility.HtmlEncode(period)}</strong> has been cancelled, as you asked. Your leave balance has been restored.",
                "Employee Leave Management System"),
            LeaveEventType.CancellationDeclined => Build(
                "Leave Stays Approved",
                $"Your leave from {period} was not cancelled and stays approved.",
                "Not cancelled",
                "#b45309",
                $"Your leave from <strong>{WebUtility.HtmlEncode(period)}</strong> was not cancelled and stays approved.",
                "Employee Leave Management System"),
            LeaveEventType.Recorded => Build(
                "Leave Entered by HR",
                $"HR entered approved leave for you from {period}.",
                "Approved",
                "#15803d",
                $"HR entered approved leave for you from <strong>{WebUtility.HtmlEncode(period)}</strong>.",
                "Employee Leave Management System"),
            LeaveEventType.RecordCancelled => Build(
                "Leave Cancelled by HR",
                $"HR cancelled the leave from {period} that HR had entered for you.",
                "Cancelled",
                "#b45309",
                $"HR cancelled the leave from <strong>{WebUtility.HtmlEncode(period)}</strong> that HR had entered for you.",
                "Employee Leave Management System"),
            LeaveEventType.DaysReturned => Build(
                "Your Leave Costs Less",
                $"Your leave from {period} costs {returned} days less, because of a new public holiday.",
                "Days returned",
                "#15803d",
                $"Your leave from <strong>{WebUtility.HtmlEncode(period)}</strong> costs {returned} days less, because of a new public holiday.",
                "Employee Leave Management System"),
            LeaveEventType.CancelledAfterLastDay => Build(
                "Leave Cancelled",
                $"Your leave from {period} was cancelled, because it is after your last working day.",
                "Cancelled",
                "#b45309",
                $"Your leave from <strong>{WebUtility.HtmlEncode(period)}</strong> was cancelled, because it is after your last working day.",
                "Employee Leave Management System"),
            LeaveEventType.ShortenedToLastDay => Build(
                "Leave Ends Earlier",
                $"Your leave from {start} now ends on {end}, your last working day.",
                "Changed",
                "#b45309",
                $"Your leave from <strong>{start}</strong> now ends on <strong>{end}</strong>, your last working day.",
                "Employee Leave Management System"),
            LeaveEventType.CarryOverReminder => Build(
                "Annual Days Expire Soon",
                $"Use {carriedOver} annual days of last year by {end}. They expire after that.",
                "Reminder",
                "#1d4ed8",
                $"Use {carriedOver} annual days of last year by <strong>{end}</strong>. They expire after that.",
                "Employee Leave Management System"),
            LeaveEventType.ForwardedToHr => Build(
                "Leave Request Is With HR",
                $"Your manager approved your leave request from {period}. HR has to approve it too.",
                "Waiting for HR",
                "#1d4ed8",
                $"Your manager approved your leave request from <strong>{WebUtility.HtmlEncode(period)}</strong>. HR has to approve it too.",
                "Employee Leave Management System"),
            LeaveEventType.SecondApprovalNeeded => Build(
                "Leave Request Needs HR",
                $"A manager approved {leaveEvent.LeaveType} leave from {period}. HR has to approve it too.",
                "Action Required",
                "#1d4ed8",
                $"A manager approved <strong>{WebUtility.HtmlEncode(leaveEvent.LeaveType)}</strong> leave from <strong>{WebUtility.HtmlEncode(period)}</strong>. HR has to approve it too.",
                "Employee Leave Management System"),
            LeaveEventType.CommentAdded => Build(
                "New Comment on a Leave Request",
                $"There is a new comment on the leave request from {period}. Sign in to read it.",
                "Comment",
                "#1d4ed8",
                $"There is a new comment on the leave request from <strong>{WebUtility.HtmlEncode(period)}</strong>. Sign in to read it.",
                "Employee Leave Management System"),
            LeaveEventType.OvertimeRequested => Build(
                "Time Off for Overtime",
                $"An employee asks for {overtime} days off for overtime on {start}.",
                "Action Required",
                "#1d4ed8",
                $"An employee asks for {overtime} days off for overtime on <strong>{start}</strong>.",
                "Employee Leave Management System"),
            LeaveEventType.OvertimeApproved => Build(
                "Overtime Approved",
                $"You get {overtime} days off for overtime on {start}. Take them by {end}.",
                "Approved",
                "#15803d",
                $"You get {overtime} days off for overtime on <strong>{start}</strong>. Take them by <strong>{end}</strong>.",
                "Employee Leave Management System"),
            LeaveEventType.OvertimeRejected => Build(
                "Overtime Rejected",
                $"Your overtime on {start} was rejected: {leaveEvent.RejectionReason}",
                "Rejected",
                "#b91c1c",
                $"Your overtime on <strong>{start}</strong> was rejected.<br/><br/><strong>Reason:</strong> {WebUtility.HtmlEncode(leaveEvent.RejectionReason ?? string.Empty)}",
                "Employee Leave Management System"),
            _ => null
        };
    }

    private static (string Subject, string PlainText, string Html)? RenderThai(
        LeaveEvent leaveEvent,
        string start,
        string end)
    {
        var period = $"{start} ถึง {end}";
        var returned = (leaveEvent.ReturnedDays ?? 0).ToString("0.#", CultureInfo.InvariantCulture);
        var carriedOver = (leaveEvent.CarriedOverDays ?? 0).ToString("0.#", CultureInfo.InvariantCulture);
        var overtime = (leaveEvent.OvertimeDays ?? 0).ToString("0.#", CultureInfo.InvariantCulture);
        var leaveTypeTh = leaveEvent.LeaveType switch
        {
            LeaveType.Annual => "ลาพักร้อน",
            LeaveType.Sick => "ลาป่วย",
            LeaveType.Personal => "ลากิจ",
            _ => leaveEvent.LeaveTypeTh ?? leaveEvent.LeaveType
        };

        return leaveEvent.Type switch
        {
            LeaveEventType.Approved => Build(
                "คำขอลาได้รับอนุมัติแล้ว",
                $"คำขอลาของคุณตั้งแต่วันที่ {period} ได้รับการอนุมัติแล้ว",
                "อนุมัติแล้ว",
                "#15803d",
                $"คำขอลาของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> ได้รับการอนุมัติแล้ว",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.Rejected => Build(
                "คำขอลาไม่ได้รับอนุมัติ",
                $"คำขอลาของคุณตั้งแต่วันที่ {period} ถูกปฏิเสธ: {leaveEvent.RejectionReason}",
                "ถูกปฏิเสธ",
                "#b91c1c",
                $"คำขอลาของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> ถูกปฏิเสธ<br/><br/><strong>เหตุผล:</strong> {WebUtility.HtmlEncode(leaveEvent.RejectionReason ?? string.Empty)}",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.Expired => Build(
                "คำขอลาหมดอายุแล้ว",
                $"คำขอลาของคุณตั้งแต่วันที่ {period} หมดอายุหลังจากไม่มีการตอบกลับภายใน {leaveEvent.ExpiryDays} วัน",
                "หมดอายุ",
                "#b45309",
                $"คำขอลาของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> หมดอายุหลังจากไม่มีการตอบกลับภายใน {leaveEvent.ExpiryDays} วัน ระบบได้คืนวันลาคงเหลือให้คุณแล้ว",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.Reminder => Build(
                "แจ้งเตือนคำขอลาที่รอการพิจารณา",
                $"แจ้งเตือน: มีคำขอ{leaveTypeTh}ตั้งแต่วันที่ {period} รอการพิจารณาจากคุณ",
                "รอการพิจารณา",
                "#1d4ed8",
                $"แจ้งเตือน: มีคำขอ<strong>{WebUtility.HtmlEncode(leaveTypeTh)}</strong>ตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> รอการพิจารณาจากคุณ",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.CancellationRequested => Build(
                "มีคำขอยกเลิกการลาที่อนุมัติแล้ว",
                $"พนักงานขอยกเลิก{leaveTypeTh}ที่อนุมัติแล้ว ตั้งแต่วันที่ {period}",
                "รอการพิจารณา",
                "#1d4ed8",
                $"พนักงานขอยกเลิก<strong>{WebUtility.HtmlEncode(leaveTypeTh)}</strong>ที่อนุมัติแล้ว ตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> การลายังคงอนุมัติอยู่จนกว่าคุณจะตัดสินใจ",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.CancellationApproved => Build(
                "ยกเลิกการลาที่อนุมัติแล้วเรียบร้อย",
                $"การลาที่อนุมัติแล้วของคุณตั้งแต่วันที่ {period} ถูกยกเลิกตามที่คุณขอ",
                "ยกเลิกแล้ว",
                "#15803d",
                $"การลาที่อนุมัติแล้วของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> ถูกยกเลิกตามที่คุณขอ ระบบได้คืนวันลาคงเหลือให้คุณแล้ว",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.CancellationDeclined => Build(
                "การลายังคงอนุมัติอยู่",
                $"การลาของคุณตั้งแต่วันที่ {period} ไม่ถูกยกเลิกและยังคงอนุมัติอยู่",
                "ไม่ยกเลิก",
                "#b45309",
                $"การลาของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> ไม่ถูกยกเลิกและยังคงอนุมัติอยู่",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.Recorded => Build(
                "ฝ่ายบุคคลบันทึกการลาให้คุณ",
                $"ฝ่ายบุคคลบันทึกการลาที่อนุมัติแล้วให้คุณ ตั้งแต่วันที่ {period}",
                "อนุมัติแล้ว",
                "#15803d",
                $"ฝ่ายบุคคลบันทึกการลาที่อนุมัติแล้วให้คุณ ตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong>",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.RecordCancelled => Build(
                "ฝ่ายบุคคลยกเลิกการลา",
                $"ฝ่ายบุคคลยกเลิกการลาที่เคยบันทึกให้คุณ ตั้งแต่วันที่ {period}",
                "ยกเลิกแล้ว",
                "#b45309",
                $"ฝ่ายบุคคลยกเลิกการลาที่เคยบันทึกให้คุณ ตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong>",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.DaysReturned => Build(
                "การลาของคุณใช้วันน้อยลง",
                $"การลาของคุณตั้งแต่วันที่ {period} ใช้วันลาน้อยลง {returned} วัน เพราะมีวันหยุดราชการเพิ่ม",
                "คืนวันลา",
                "#15803d",
                $"การลาของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> ใช้วันลาน้อยลง {returned} วัน เพราะมีวันหยุดราชการเพิ่ม",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.CancelledAfterLastDay => Build(
                "การลาถูกยกเลิก",
                $"การลาของคุณตั้งแต่วันที่ {period} ถูกยกเลิก เพราะอยู่หลังวันทำงานวันสุดท้ายของคุณ",
                "ยกเลิกแล้ว",
                "#b45309",
                $"การลาของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> ถูกยกเลิก เพราะอยู่หลังวันทำงานวันสุดท้ายของคุณ",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.ShortenedToLastDay => Build(
                "การลาสิ้นสุดเร็วขึ้น",
                $"การลาของคุณที่เริ่มวันที่ {start} สิ้นสุดวันที่ {end} ซึ่งเป็นวันทำงานวันสุดท้ายของคุณ",
                "เปลี่ยนแปลง",
                "#b45309",
                $"การลาของคุณที่เริ่มวันที่ <strong>{start}</strong> สิ้นสุดวันที่ <strong>{end}</strong> ซึ่งเป็นวันทำงานวันสุดท้ายของคุณ",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.CarryOverReminder => Build(
                "วันลาพักร้อนใกล้หมดอายุ",
                $"ใช้วันลาพักร้อนที่ยกมาจากปีที่แล้ว {carriedOver} วันภายในวันที่ {end} หลังจากนั้นจะหมดอายุ",
                "แจ้งเตือน",
                "#1d4ed8",
                $"ใช้วันลาพักร้อนที่ยกมาจากปีที่แล้ว {carriedOver} วันภายในวันที่ <strong>{end}</strong> หลังจากนั้นจะหมดอายุ",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.ForwardedToHr => Build(
                "คำขอลาอยู่ที่ฝ่ายบุคคล",
                $"หัวหน้าอนุมัติคำขอลาของคุณตั้งแต่วันที่ {period} แล้ว และต้องให้ฝ่ายบุคคลอนุมัติด้วย",
                "รอฝ่ายบุคคล",
                "#1d4ed8",
                $"หัวหน้าอนุมัติคำขอลาของคุณตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> แล้ว และต้องให้ฝ่ายบุคคลอนุมัติด้วย",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.SecondApprovalNeeded => Build(
                "คำขอลาต้องให้ฝ่ายบุคคลอนุมัติ",
                $"หัวหน้าอนุมัติ{leaveEvent.LeaveTypeTh ?? leaveEvent.LeaveType}ตั้งแต่วันที่ {period} แล้ว และต้องให้ฝ่ายบุคคลอนุมัติด้วย",
                "ต้องดำเนินการ",
                "#1d4ed8",
                $"หัวหน้าอนุมัติ<strong>{WebUtility.HtmlEncode(leaveEvent.LeaveTypeTh ?? leaveEvent.LeaveType)}</strong>ตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> แล้ว และต้องให้ฝ่ายบุคคลอนุมัติด้วย",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.CommentAdded => Build(
                "มีความคิดเห็นใหม่ในคำขอลา",
                $"มีความคิดเห็นใหม่ในคำขอลาตั้งแต่วันที่ {period} เข้าสู่ระบบเพื่ออ่าน",
                "ความคิดเห็น",
                "#1d4ed8",
                $"มีความคิดเห็นใหม่ในคำขอลาตั้งแต่วันที่ <strong>{WebUtility.HtmlEncode(period)}</strong> เข้าสู่ระบบเพื่ออ่าน",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.OvertimeRequested => Build(
                "ขอวันหยุดชดเชย",
                $"พนักงานขอวันหยุดชดเชย {overtime} วันสำหรับการทำงานล่วงเวลาวันที่ {start}",
                "ต้องดำเนินการ",
                "#1d4ed8",
                $"พนักงานขอวันหยุดชดเชย {overtime} วันสำหรับการทำงานล่วงเวลาวันที่ <strong>{start}</strong>",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.OvertimeApproved => Build(
                "อนุมัติวันหยุดชดเชยแล้ว",
                $"คุณได้วันหยุดชดเชย {overtime} วันสำหรับการทำงานล่วงเวลาวันที่ {start} ใช้ภายในวันที่ {end}",
                "อนุมัติแล้ว",
                "#15803d",
                $"คุณได้วันหยุดชดเชย {overtime} วันสำหรับการทำงานล่วงเวลาวันที่ <strong>{start}</strong> ใช้ภายในวันที่ <strong>{end}</strong>",
                "ระบบจัดการวันลาพนักงาน"),
            LeaveEventType.OvertimeRejected => Build(
                "ไม่อนุมัติวันหยุดชดเชย",
                $"คำขอวันหยุดชดเชยสำหรับวันที่ {start} ถูกปฏิเสธ: {leaveEvent.RejectionReason}",
                "ถูกปฏิเสธ",
                "#b91c1c",
                $"คำขอวันหยุดชดเชยสำหรับวันที่ <strong>{start}</strong> ถูกปฏิเสธ<br/><br/><strong>เหตุผล:</strong> {WebUtility.HtmlEncode(leaveEvent.RejectionReason ?? string.Empty)}",
                "ระบบจัดการวันลาพนักงาน"),
            _ => null
        };
    }

    internal static (string Subject, string PlainText, string Html) Build(
        string subject,
        string plainText,
        string badge,
        string badgeColor,
        string bodyHtml,
        string footer)
    {
        var html = $"""
            <!DOCTYPE html>
            <html>
            <body style="margin:0;padding:24px;background:#f4f5f7;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;color:#1f2937;">
              <div style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:10px;padding:24px;border:1px solid #e5e7eb;">
                <span style="display:inline-block;padding:4px 10px;border-radius:999px;background:{badgeColor};color:#ffffff;font-size:12px;font-weight:600;">{WebUtility.HtmlEncode(badge)}</span>
                <h2 style="margin:14px 0 12px;font-size:18px;color:#111827;">{WebUtility.HtmlEncode(subject)}</h2>
                <p style="margin:0 0 20px;font-size:14px;line-height:1.6;color:#374151;">{bodyHtml}</p>
                <hr style="border:none;border-top:1px solid #e5e7eb;margin:20px 0;"/>
                <p style="margin:0;font-size:12px;color:#6b7280;">{WebUtility.HtmlEncode(footer)}</p>
              </div>
            </body>
            </html>
            """;

        return ($"Leave Management: {subject}", plainText, html);
    }
}
