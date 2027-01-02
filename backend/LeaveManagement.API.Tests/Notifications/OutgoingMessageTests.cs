using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class OutgoingMessageTests : IClassFixture<LeaveApiFactory>, IAsyncLifetime
{
    private const string Address = "pat@example.com";
    private readonly LeaveApiFactory factory;
    private readonly WebApplicationFactory<Program> app;
    private readonly Mailbox mailbox = new();

    public OutgoingMessageTests(LeaveApiFactory factory)
    {
        this.factory = factory;
        app = factory.WithMailbox(mailbox);
    }

    public Task InitializeAsync() => factory.ResetDatabaseAsync();

    public async Task DisposeAsync() => await app.DisposeAsync();

    [Fact]
    public async Task An_email_waits_encrypted_until_the_mail_server_is_back()
    {
        var leaveEvent = await NewEventAsync();
        mailbox.Failure = new IOException("SMTP reset");

        await HandleAsync(leaveEvent);
        var now = DateTime.UtcNow.AddSeconds(1);
        await app.SendWaitingAsync(now);
        // Not yet
        await app.SendWaitingAsync(now.AddSeconds(5));
        Assert.Equal(1, mailbox.Attempts);
        var waiting = await factory.QueryAsync(db => db.OutgoingMessages.SingleAsync());
        Assert.DoesNotContain(Address, waiting.EncryptedContent);
        Assert.Equal(1, waiting.Attempts);

        mailbox.Failure = null;
        await app.SendWaitingAsync(now.AddSeconds(11));
        await app.SendWaitingAsync(now.AddHours(1));

        var email = Assert.Single(mailbox.Emails);
        Assert.Equal(Address, email.Address);
        Assert.Contains("คำขอลาได้รับอนุมัติแล้ว", email.Subject);
        Assert.False(await factory.QueryAsync(db => db.OutgoingMessages.AnyAsync()));
    }

    [Fact]
    public async Task An_event_that_arrives_twice_and_two_senders_give_one_email()
    {
        var leaveEvent = await NewEventAsync();

        await Task.WhenAll(HandleAsync(leaveEvent), HandleAsync(leaveEvent));
        await HandleAsync(leaveEvent);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => app.SendWaitingAsync()));

        Assert.Single(mailbox.Emails);
    }

    [Fact]
    public async Task An_email_is_given_up_when_the_address_does_not_exist_or_after_two_days()
    {
        mailbox.Failure = new MessageRefusedException("No such mailbox");
        await HandleAsync(await NewEventAsync());
        await app.SendWaitingAsync();
        Assert.False(await factory.QueryAsync(db => db.OutgoingMessages.AnyAsync()));

        mailbox.Failure = new IOException("The mail server is away");
        await HandleAsync(await NewEventAsync());
        var now = DateTime.UtcNow.AddSeconds(1);
        var end = now.AddDays(3);
        for (; now < end; now = now.AddMinutes(30))
        {
            await app.SendWaitingAsync(now);
        }

        Assert.InRange(mailbox.Attempts, 40, 60);
        Assert.False(await factory.QueryAsync(db => db.OutgoingMessages.AnyAsync()));
    }

    [Fact]
    public async Task Nobody_gets_an_email_who_did_not_turn_it_on()
    {
        await HandleAsync(await NewEventAsync(enabled: false));

        Assert.Equal(0, await app.SendWaitingAsync());
        Assert.Equal(1, await factory.QueryAsync(db => db.Notifications.CountAsync()));
    }

    private Task HandleAsync(LeaveEvent leaveEvent)
    {
        return app.InScopeAsync(services =>
            services.GetRequiredService<LeaveEventHandler>().HandleAsync(leaveEvent, CancellationToken.None));
    }

    private async Task<LeaveEvent> NewEventAsync(bool enabled = true)
    {
        var employee = await factory.AddEmployeeAsync();
        await factory.QueryAsync(db =>
        {
            db.NotificationPreferences.Add(new NotificationPreference
            {
                UserId = employee.Id, EmailEnabled = enabled, EmailAddress = Address, Language = "th"
            });
            return db.SaveChangesAsync();
        });
        return new LeaveEvent(
            Guid.NewGuid(), LeaveEventType.Approved, Guid.NewGuid(), employee.Id, LeaveType.Annual,
            new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 2), 30, null, DateTime.UtcNow);
    }
}
