using System.Security.Cryptography;
using System.Text;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;

namespace LeaveManagement.Leave;

/// <summary>The calendar of a team for programs such as Outlook, which cannot sign in and use a token in the address.</summary>
internal sealed class CalendarFeedService(
    ICalendarFeedRepository repository,
    IUserDirectory users,
    ILeaveTypeRepository types,
    TeamService teamService)
{
    /// <summary>The same words as in the app, in i18n.th.ts.</summary>
    private static readonly Dictionary<string, string> Thai = new()
    {
        ["Team Leave Calendar"] = "ปฏิทินการลาของทีม",
        ["Public Holiday"] = "วันหยุดราชการ",
        [TeamCalendarEntry.Away] = "ลา",
        [nameof(HalfDayPart.Morning)] = "ช่วงเช้า",
        [nameof(HalfDayPart.Afternoon)] = "ช่วงบ่าย",
        [nameof(LeaveRequestStatus.Pending)] = "รออนุมัติ",
        [nameof(LeaveRequestStatus.Approved)] = "อนุมัติแล้ว"
    };

    public async Task<CalendarFeedTokenResponse> GetOrCreateTokenAsync(
        Guid userId,
        bool rotate,
        CancellationToken cancellationToken)
    {
        var feedToken = await repository.FindByUserAsync(userId, cancellationToken);
        if (feedToken is null)
        {
            feedToken = new CalendarFeedToken { UserId = userId };
            repository.Add(feedToken);
            rotate = true;
        }

        if (rotate)
        {
            feedToken.Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            feedToken.UpdatedAt = DateTime.UtcNow;
            await repository.SaveChangesAsync(cancellationToken);
        }

        return new CalendarFeedTokenResponse(feedToken.Token, $"/api/team/calendar.ics?token={feedToken.Token}");
    }

    public async Task<string?> BuildAsync(string token, bool thai, CancellationToken cancellationToken)
    {
        var feedToken = await repository.FindByTokenAsync(token, cancellationToken);
        if (feedToken is null)
        {
            return null;
        }

        var user = await users.FindUserAsync(feedToken.UserId, cancellationToken);
        if (user is not { IsActive: true })
        {
            return null;
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var calendar = await teamService.GetCalendarAsync(
            user.Id, user.Role, today.AddMonths(-2), today.AddMonths(10), cancellationToken);

        var thaiTypes = thai
            ? (await types.ListAsync(cancellationToken)).ToDictionary(type => type.Name, type => type.ThaiName)
            : [];

        var sb = new StringBuilder();
        sb.AppendLine("BEGIN:VCALENDAR");
        sb.AppendLine("VERSION:2.0");
        sb.AppendLine("PRODID:-//LeaveManagement//TeamCalendar//EN");
        sb.AppendLine($"X-WR-CALNAME:{Text("Team Leave Calendar")}");

        foreach (var holiday in calendar.Holidays)
        {
            sb.AppendLine("BEGIN:VEVENT");
            sb.AppendLine($"UID:holiday-{holiday.Id}@leavemanagement");
            sb.AppendLine($"DTSTART;VALUE=DATE:{holiday.Date:yyyyMMdd}");
            sb.AppendLine($"DTEND;VALUE=DATE:{holiday.Date.AddDays(1):yyyyMMdd}");
            sb.AppendLine($"SUMMARY:{Text("Public Holiday")} - {EscapeIcal(holiday.Name)}");
            sb.AppendLine("END:VEVENT");
        }

        foreach (var entry in calendar.Entries)
        {
            var half = entry.HalfDay == "Full" ? string.Empty : $" ({Text(entry.HalfDay)})";
            sb.AppendLine("BEGIN:VEVENT");
            sb.AppendLine($"UID:leave-{entry.Id}@leavemanagement");
            sb.AppendLine($"DTSTART;VALUE=DATE:{entry.StartDate:yyyyMMdd}");
            sb.AppendLine($"DTEND;VALUE=DATE:{entry.EndDate.AddDays(1):yyyyMMdd}");
            sb.AppendLine($"SUMMARY:{EscapeIcal(entry.EmployeeName)} - {EscapeIcal(thaiTypes.GetValueOrDefault(entry.LeaveType) ?? Text(entry.LeaveType))}{half} [{Text(entry.Status)}]");
            sb.AppendLine("END:VEVENT");
        }

        sb.AppendLine("END:VCALENDAR");
        return sb.ToString();

        string Text(string english) => thai && Thai.TryGetValue(english, out var text) ? text : english;
    }

    private static string EscapeIcal(string text) =>
        text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");
}
