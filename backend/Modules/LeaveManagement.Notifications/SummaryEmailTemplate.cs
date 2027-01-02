using System.Net;
using System.Text;
using LeaveManagement.Leave.Contracts;

namespace LeaveManagement.Notifications;

/// <summary>One email with what waits for a decision, and who is away.</summary>
internal static class SummaryEmailTemplate
{
    public static (string Subject, string PlainText, string Html) Render(
        TeamSummary summary,
        DateOnly from,
        DateOnly to,
        string? appBaseUrl,
        string? language)
    {
        var thai = NotificationEmailTemplates.NormalizeLanguage(language) == "th";
        var oneDay = from == to;
        var text = new StringBuilder();
        var html = new StringBuilder();

        AddList(
            thai ? $"คำขอลาที่รอคุณพิจารณา: {summary.ToDecideCount}" : $"Leave requests that wait for you: {summary.ToDecideCount}",
            summary.ToDecide,
            summary.ToDecideCount);
        AddLine(
            summary.Cancellations,
            thai ? $"คำขอยกเลิกการลาที่อนุมัติแล้ว: {summary.Cancellations}" : $"Requests to cancel approved leave: {summary.Cancellations}");
        AddLine(
            summary.Overtime,
            thai ? $"คำขอวันหยุดชดเชย: {summary.Overtime}" : $"Requests for time off for overtime: {summary.Overtime}");
        AddList(
            (thai, oneDay) switch
            {
                (true, true) => $"ผู้ที่ลาวันนี้: {summary.AwayCount}",
                (true, false) => $"ผู้ที่ลาสัปดาห์นี้: {summary.AwayCount}",
                (false, true) => $"Away today: {summary.AwayCount}",
                _ => $"Away this week: {summary.AwayCount}"
            },
            summary.Away,
            summary.AwayCount);

        if (appBaseUrl is { Length: > 0 })
        {
            var open = thai ? "เปิดระบบ" : "Open the app";
            text.Append(open).Append(": ").Append(appBaseUrl).Append('\n');
            html.Append($"<a href=\"{WebUtility.HtmlEncode(appBaseUrl)}\">{open}</a>");
        }

        var subject = (thai, oneDay) switch
        {
            (true, true) => $"สรุปการลาวันที่ {from:yyyy-MM-dd}",
            (true, false) => $"สรุปการลาประจำสัปดาห์ {from:yyyy-MM-dd} ถึง {to:yyyy-MM-dd}",
            (false, true) => $"Leave Summary of {from:yyyy-MM-dd}",
            _ => $"Weekly Leave Summary, {from:yyyy-MM-dd} to {to:yyyy-MM-dd}"
        };
        return NotificationEmailTemplates.Build(
            subject,
            text.ToString().TrimEnd(),
            thai ? "สรุป" : "Summary",
            "#1d4ed8",
            html.ToString(),
            thai
                ? "ระบบจัดการวันลาพนักงาน เปลี่ยนหรือปิดอีเมลนี้ได้ในการตั้งค่าบัญชี"
                : "Employee Leave Management System. Change or turn off this email in your account settings");

        void AddLine(int count, string line)
        {
            if (count > 0)
            {
                text.Append(line).Append("\n\n");
                html.Append($"<strong>{line}</strong><br/><br/>");
            }
        }

        void AddList(string title, IReadOnlyList<SummaryLeave> leaves, int count)
        {
            if (count == 0)
            {
                return;
            }

            text.Append(title).Append('\n');
            html.Append($"<strong>{title}</strong><br/>");
            foreach (var leave in leaves)
            {
                var period = leave.StartDate == leave.EndDate
                    ? $"{leave.StartDate:yyyy-MM-dd}"
                    : $"{leave.StartDate:yyyy-MM-dd} {(thai ? "ถึง" : "to")} {leave.EndDate:yyyy-MM-dd}";
                text.Append($"- {leave.EmployeeName}, {period}\n");
                html.Append($"{WebUtility.HtmlEncode(leave.EmployeeName)}, {period}<br/>");
            }

            if (count > leaves.Count)
            {
                var more = thai ? $"และอีก {count - leaves.Count} รายการ" : $"and {count - leaves.Count} more";
                text.Append(more).Append('\n');
                html.Append($"{more}<br/>");
            }

            text.Append('\n');
            html.Append("<br/>");
        }
    }
}
