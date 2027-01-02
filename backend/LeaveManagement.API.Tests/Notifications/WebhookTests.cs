using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Leave;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Messaging;
using LeaveManagement.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaveManagement.API.Tests.Notifications;

public sealed class WebhookTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2027, 5, 3);

    private readonly LeaveApiFactory factory = new()
    {
        Settings = new Dictionary<string, string> { ["WEBHOOK_ALLOWED_HOSTS"] = "127.0.0.1" }
    };

    private WebhookReceiver receiver = null!;
    private HttpClient hr = null!;

    public async Task InitializeAsync()
    {
        await factory.InitializeAsync();
        receiver = await WebhookReceiver.StartAsync();
        hr = await factory.HrAdminClientAsync();
    }

    public async Task DisposeAsync()
    {
        await receiver.DisposeAsync();
        await factory.DisposeAsync();
    }

    [Fact]
    public async Task Approved_leave_arrives_once_with_a_signature_and_without_private_text()
    {
        var (id, secret) = await AddAsync();
        var manager = await factory.AddManagerAsync();
        var employee = await factory.AddEmployeeAsync(manager);
        var requestId = await factory.ClientFor(employee).CreateLeaveAsync(Day, Day.AddDays(1));
        (await factory.ClientFor(manager).PatchAsync($"/api/leave-requests/{requestId}/approve", null)).EnsureSuccessStatusCode();
        var json = await factory.QueryAsync(db => db.OutboxEvents.Where(e => e.Type == "Approved").Select(e => e.Payload).SingleAsync());

        // Kafka can deliver it twice
        await HandleAsync(LeaveEvent.FromJson(json));
        await HandleAsync(LeaveEvent.FromJson(json));
        await SendAsync(DateTime.UtcNow);
        await SendAsync(DateTime.UtcNow);

        var (headers, body) = Assert.Single(receiver.Received);
        var hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{headers["X-Leave-Timestamp"]}.{body}"));
        Assert.Equal($"sha256={Convert.ToHexStringLower(hash)}", headers["X-Leave-Signature"]);
        Assert.Equal("leave.approved", headers["X-Leave-Event"]);
        Assert.DoesNotContain("Test leave", body);
        var message = JsonDocument.Parse(body).RootElement;
        Assert.Equal(requestId, message.GetProperty("leaveRequestId").GetGuid());
        Assert.Equal(employee.Username, message.GetProperty("employeeUsername").GetString());
        Assert.Equal(2, message.GetProperty("days").GetDecimal());
        Assert.Equal("2027-05-04", message.GetProperty("endDate").GetString());

        var listed = (await ListAsync()).Single();
        Assert.Equal(id, listed.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.String, listed.GetProperty("lastDeliveredAt").ValueKind);
        Assert.Equal(0, listed.GetProperty("waiting").GetInt32());
    }

    [Theory]
    [InlineData(LeaveEventType.Requested, null)]
    [InlineData(LeaveEventType.Rejected, null)]
    [InlineData(LeaveEventType.Cancelled, null)]
    [InlineData(LeaveEventType.CommentAdded, null)]
    [InlineData(LeaveEventType.Recorded, "leave.approved")]
    [InlineData(LeaveEventType.DaysReturned, "leave.changed")]
    [InlineData(LeaveEventType.CancellationApproved, "leave.cancelled")]
    public async Task Only_changes_of_approved_leave_are_sent(LeaveEventType type, string? expected)
    {
        await AddAsync();

        await HandleAsync(NewEvent(type));
        await SendAsync(DateTime.UtcNow);

        Assert.Equal(expected is null ? [] : [expected], receiver.Received.Select(r => r.Headers["X-Leave-Event"].ToString()));
    }

    [Fact]
    public async Task A_message_is_tried_again_later_until_it_is_given_up_and_HR_can_send_it_again()
    {
        var (id, _) = await AddAsync();
        receiver.AnswersWith = 500;
        await HandleAsync(NewEvent(LeaveEventType.Approved));
        var now = DateTime.UtcNow.AddSeconds(1);

        await SendAsync(now);
        // Not yet
        await SendAsync(now.AddSeconds(30));
        Assert.Single(receiver.Received);
        var waiting = (await ListAsync()).Single();
        Assert.Equal(1, waiting.GetProperty("waiting").GetInt32());
        Assert.Equal("The other system answered with 500", waiting.GetProperty("lastError").GetString());

        foreach (var delay in WebhookSender.RetryDelays)
        {
            now += delay;
            await SendAsync(now);
        }

        Assert.Equal(1 + WebhookSender.RetryDelays.Length, receiver.Received.Count);
        Assert.Single(receiver.Received.Select(r => r.Headers["X-Leave-Delivery"].ToString()).Distinct());
        Assert.Equal(1, (await ListAsync()).Single().GetProperty("failed").GetInt32());
        await SendAsync(now.AddYears(1));
        Assert.Equal(1 + WebhookSender.RetryDelays.Length, receiver.Received.Count);

        receiver.AnswersWith = 204;
        (await hr.PostAsync($"/api/webhooks/{id}/retry", null)).EnsureSuccessStatusCode();
        await SendAsync(DateTime.UtcNow);
        var listed = (await ListAsync()).Single();
        Assert.Equal(0, listed.GetProperty("failed").GetInt32());
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("lastError").ValueKind);
    }

    [Fact]
    public async Task Two_instances_do_not_send_the_same_message()
    {
        await AddAsync();
        for (var i = 0; i < 10; i++)
        {
            await HandleAsync(NewEvent(LeaveEventType.Approved));
        }

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendAsync(DateTime.UtcNow)));

        Assert.Equal(10, receiver.Received.Count);
    }

    [Fact]
    public async Task HR_tests_a_webhook_and_a_redirect_is_not_followed()
    {
        var (id, _) = await AddAsync();

        (await hr.PostAsync($"/api/webhooks/{id}/test", null)).EnsureSuccessStatusCode();
        Assert.Equal("test", Assert.Single(receiver.Received).Headers["X-Leave-Event"]);

        receiver.AnswersWith = 302;
        var redirected = await hr.PostAsync($"/api/webhooks/{id}/test", null);
        Assert.Equal(HttpStatusCode.Conflict, redirected.StatusCode);
        Assert.Equal("WEBHOOK_FAILED", await redirected.ErrorCodeAsync());
        Assert.Equal(2, receiver.Received.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await hr.PostAsync($"/api/webhooks/{Guid.NewGuid()}/test", null)).StatusCode);
    }

    [Theory]
    [InlineData("Payroll", "http://example.com/hook")]
    [InlineData("Payroll", "https://localhost/hook")]
    [InlineData("Payroll", "https://[::1]/hook")]
    [InlineData("Payroll", "https://[::ffff:10.0.0.1]/hook")]
    [InlineData("Payroll", "https://169.254.169.254/latest/meta-data")]
    [InlineData("Payroll", "https://192.168.1.10/hook")]
    [InlineData("Payroll", "https://user:password@93.184.216.34/")]
    [InlineData("Payroll", "ftp://93.184.216.34/")]
    [InlineData("Payroll", "not an address")]
    [InlineData("Payroll", null)]
    [InlineData(" ", "https://93.184.216.34/")]
    public async Task An_internal_or_unsafe_address_is_refused(string name, string? url)
    {
        var response = await hr.PostAsJsonAsync("/api/webhooks", new { name, url });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("INVALID_WEBHOOK", await response.ErrorCodeAsync());
    }

    [Fact]
    public async Task An_address_that_became_internal_gets_nothing()
    {
        var id = Guid.NewGuid();
        var secrets = factory.Services.GetRequiredService<SecretBox>();
        await factory.QueryAsync(db =>
        {
            db.Webhooks.Add(new Webhook
            {
                Id = id,
                Name = "Payroll",
                // As if the DNS gave another answer than when HR added it
                Url = receiver.Url.Replace("127.0.0.1", "localhost"),
                EncryptedSecret = secrets.Encrypt(new byte[32], WebhookClient.Purpose, id),
                CreatedAt = DateTime.UtcNow
            });
            return db.SaveChangesAsync();
        });

        var response = await hr.PostAsync($"/api/webhooks/{id}/test", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("internal network", await response.Content.ReadAsStringAsync());
        Assert.Empty(receiver.Received);
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700::1111", true)]
    [InlineData("172.15.255.255", true)]
    [InlineData("172.16.0.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("::", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("2002:a00:1::", false)]
    public void Only_public_addresses_are_open(string address, bool expected)
    {
        Assert.Equal(expected, WebhookAddresses.IsPublic(IPAddress.Parse(address)));
    }

    [Fact]
    public async Task There_are_at_most_ten_and_the_activity_log_names_them_without_their_secrets()
    {
        for (var i = 0; i < Webhook.MaxCount; i++)
        {
            await AddAsync();
        }

        var tooMany = await hr.PostAsJsonAsync("/api/webhooks", new { name = "One more", url = receiver.Url });
        Assert.Equal("TOO_MANY_WEBHOOKS", await tooMany.ErrorCodeAsync());

        var id = (await ListAsync())[0].GetProperty("id").GetGuid();
        await HandleAsync(NewEvent(LeaveEventType.Approved));
        (await hr.DeleteAsync($"/api/webhooks/{id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await hr.DeleteAsync($"/api/webhooks/{id}")).StatusCode);
        await SendAsync(DateTime.UtcNow);
        Assert.Equal(Webhook.MaxCount - 1, receiver.Received.Count);

        var log = await factory.QueryAsync(db => db.ActivityLogs.Select(entry => entry.Message).ToListAsync());
        Assert.Equal(Webhook.MaxCount, log.Count(message => message == "HR admin added the webhook Payroll to 127.0.0.1."));
        Assert.Contains("HR admin deleted the webhook Payroll.", log);
    }

    [Fact]
    public async Task Only_HR_manages_webhooks()
    {
        var client = factory.ClientFor(await factory.AddManagerAsync());
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/webhooks")).StatusCode);
        Assert.Equal(
            HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/webhooks", new { name = "A", url = "B" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/webhooks/{id}/test", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/webhooks/{id}/retry", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/webhooks/{id}")).StatusCode);
    }

    private async Task<(Guid Id, string Secret)> AddAsync()
    {
        var created = await (await hr.PostAsJsonAsync("/api/webhooks", new { name = " Payroll ", url = receiver.Url })).DataAsync();
        return (created.GetProperty("webhook").GetProperty("id").GetGuid(), created.GetProperty("secret").GetString()!);
    }

    private async Task<List<JsonElement>> ListAsync()
    {
        return [.. (await (await hr.GetAsync("/api/webhooks")).DataAsync()).EnumerateArray()];
    }

    private async Task HandleAsync(LeaveEvent leaveEvent)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LeaveEventHandler>().HandleAsync(leaveEvent, default);
    }

    private Task<int> SendAsync(DateTime now)
    {
        return factory.Services.GetRequiredService<WebhookSender>().SendDueAsync(now, default);
    }

    private static LeaveEvent NewEvent(LeaveEventType type)
    {
        return new LeaveEvent(
            Guid.NewGuid(), type, Guid.NewGuid(), Guid.NewGuid(), LeaveType.Annual, Day, Day, 30, null, DateTime.UtcNow);
    }
}
