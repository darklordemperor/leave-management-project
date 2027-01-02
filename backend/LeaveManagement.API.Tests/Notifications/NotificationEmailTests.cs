using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Notifications;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class NotificationEmailTests
{
    [Fact]
    public void Renders_localized_english_and_thai_html_and_plain_text_emails()
    {
        var leaveEvent = new LeaveEvent(
            Guid.NewGuid(),
            LeaveEventType.Rejected,
            Guid.NewGuid(),
            Guid.NewGuid(),
            LeaveType.Annual,
            new DateOnly(2027, 2, 1),
            new DateOnly(2027, 2, 3),
            30,
            "Project <deadline> & freeze",
            DateTime.UtcNow);

        var en = NotificationEmailTemplates.Render(leaveEvent, "en");
        Assert.NotNull(en);
        Assert.Contains("Leave Request Rejected", en!.Value.Subject);
        Assert.Contains("Project <deadline> & freeze", en.Value.PlainText);
        Assert.Contains("Project &lt;deadline&gt; &amp; freeze", en.Value.Html);

        var th = NotificationEmailTemplates.Render(leaveEvent, "th");
        Assert.NotNull(th);
        Assert.Contains("คำขอลาไม่ได้รับอนุมัติ", th!.Value.Subject);
        Assert.Contains("2027-02-01 ถึง 2027-02-03", th.Value.PlainText);
        Assert.Contains("ระบบจัดการวันลาพนักงาน", th.Value.Html);
    }
}
