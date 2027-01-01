using System.Diagnostics.Metrics;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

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

    [Fact]
    public async Task Retries_transient_smtp_failures_and_succeeds()
    {
        var repo = new Mock<INotificationRepository>();
        var hub = CreateHubContext();
        var sender = new Mock<INotificationEmailSender>();
        using var meterFactory = new TestMeterFactory();
        var metrics = new NotificationMetrics(meterFactory);

        var userId = Guid.NewGuid();
        repo.Setup(r => r.AddOnceAsync(It.IsAny<Notification>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        repo.Setup(r => r.GetPreferenceAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NotificationPreference { UserId = userId, EmailEnabled = true, EmailAddress = "u@example.com", Language = "th" });

        var attempts = 0;
        sender.Setup(s => s.SendAsync("u@example.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                attempts++;
                return attempts == 1 ? Task.FromException(new IOException("SMTP reset")) : Task.CompletedTask;
            });

        var service = new NotificationService(repo.Object, hub.Object, sender.Object, metrics, NullLogger<NotificationService>.Instance);
        await service.NotifyAsync(
            new LeaveEvent(Guid.NewGuid(), LeaveEventType.Approved, Guid.NewGuid(), userId, LeaveType.Annual, new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 2), 30, null, DateTime.UtcNow),
            CancellationToken.None);

        Assert.Equal(2, attempts);
        sender.Verify(s => s.SendAsync(
            "u@example.com",
            It.Is<string>(subj => subj.Contains("คำขอลาได้รับอนุมัติแล้ว")),
            It.IsAny<string>(),
            It.Is<string>(html => html.Contains("<!DOCTYPE html>")),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private static Mock<IHubContext<NotificationHub>> CreateHubContext()
    {
        var clients = new Mock<IHubClients>();
        var proxy = new Mock<IClientProxy>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(proxy.Object);
        var hub = new Mock<IHubContext<NotificationHub>>();
        hub.SetupGet(h => h.Clients).Returns(clients.Object);
        return hub;
    }

    private sealed class TestMeterFactory : IMeterFactory
    {
        private readonly List<Meter> meters = [];
        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options);
            meters.Add(meter);
            return meter;
        }
        public void Dispose() => meters.ForEach(m => m.Dispose());
    }
}
