using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Data;
using LeaveManagement.Shared.Security;

namespace LeaveManagement.Notifications;

/// <summary>Tells other systems, such as payroll, about approved leave.</summary>
internal sealed class WebhookService(
    IWebhookRepository repository,
    IUserDirectory users,
    IActivityRecorder activity,
    ITransactionRunner transactions,
    WebhookAddresses addresses,
    WebhookClient client,
    SecretBox secrets)
{
    public const string InvalidName = "The webhook needs a name of up to 100 characters";
    public const string InvalidUrl = "The address has to start with https:// and be outside of the internal network";
    public static readonly string TooMany = $"There can be at most {Webhook.MaxCount} webhooks";

    public Task<IReadOnlyList<WebhookResponse>> ListAsync(CancellationToken cancellationToken)
    {
        return repository.ListAsync(cancellationToken);
    }

    public async Task<(CreatedWebhookResponse? Created, string? Problem)> CreateAsync(
        Guid hrAdminUserId,
        CreateWebhookRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > Webhook.MaxNameLength)
        {
            return (null, InvalidName);
        }

        if (addresses.Parse(request.Url) is not { } uri
            || uri.AbsoluteUri.Length > Webhook.MaxUrlLength
            || !await IsReachableAsync(uri, cancellationToken))
        {
            return (null, InvalidUrl);
        }

        var id = Guid.CreateVersion7();
        var secret = RandomNumberGenerator.GetBytes(32);
        var now = DateTime.UtcNow;
        var added = await transactions.RunAsync(async token =>
        {
            if (await repository.LockAndCountAsync(token) >= Webhook.MaxCount)
            {
                return false;
            }

            repository.Add(new Webhook
            {
                Id = id,
                Name = name,
                Url = uri.AbsoluteUri,
                EncryptedSecret = secrets.Encrypt(secret, WebhookClient.Purpose, id),
                CreatedAt = now
            });
            // Only the host: the rest of the address may have a key of the other system
            activity.AddSettingsChange(hrAdminUserId, $"HR admin added the webhook {name} to {uri.Host}.");
            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);

        return added
            ? (new CreatedWebhookResponse(
                new WebhookResponse(id, name, uri.AbsoluteUri, now), Convert.ToHexStringLower(secret)), null)
            : (null, TooMany);
    }

    public async Task<bool> DeleteAsync(Guid hrAdminUserId, Guid id, CancellationToken cancellationToken)
    {
        if (await repository.FindAsync(id, cancellationToken) is not { } webhook)
        {
            return false;
        }

        repository.Remove(webhook);
        activity.AddSettingsChange(hrAdminUserId, $"HR admin deleted the webhook {webhook.Name}.");
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>A message without leave, sent at once.</summary>
    public async Task<(bool Found, string? Error)> TestAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await repository.FindAsync(id, cancellationToken) is not { } webhook)
        {
            return (false, null);
        }

        var messageId = Guid.CreateVersion7();
        var body = JsonSerializer.Serialize(
            new { id = messageId, type = "test", occurredAt = DateTime.UtcNow }, JsonSerializerOptions.Web);
        return (true, await client.SendAsync(webhook, messageId, "test", body, cancellationToken));
    }

    /// <summary>Null when there is no such webhook, otherwise how many messages are sent again.</summary>
    public async Task<int?> RetryFailedAsync(Guid id, CancellationToken cancellationToken)
    {
        return await repository.FindAsync(id, cancellationToken) is null
            ? null
            : await repository.RetryFailedAsync(id, DateTime.UtcNow, cancellationToken);
    }

    /// <summary>Saves a message for every webhook. <see cref="WebhookSender"/> sends it.</summary>
    public async Task EnqueueAsync(LeaveEvent leaveEvent, CancellationToken cancellationToken)
    {
        if (TypeOf(leaveEvent.Type) is not { } type
            || await repository.ListIdsAsync(cancellationToken) is not { Count: > 0 } webhookIds)
        {
            return;
        }

        var usernames = await users.GetUsernamesAsync([leaveEvent.EmployeeId], cancellationToken);
        // No reasons, comments, or rejections: they are private
        var body = JsonSerializer.Serialize(
            new
            {
                id = leaveEvent.Id,
                type,
                occurredAt = leaveEvent.OccurredAt,
                leaveRequestId = leaveEvent.LeaveRequestId,
                employeeId = leaveEvent.EmployeeId,
                employeeUsername = usernames.GetValueOrDefault(leaveEvent.EmployeeId),
                leaveType = leaveEvent.LeaveType,
                startDate = leaveEvent.StartDate,
                endDate = leaveEvent.EndDate,
                days = leaveEvent.Days
            },
            JsonSerializerOptions.Web);
        var now = DateTime.UtcNow;
        foreach (var webhookId in webhookIds)
        {
            await repository.AddDeliveryOnceAsync(
                new WebhookDelivery
                {
                    Id = Guid.CreateVersion7(),
                    WebhookId = webhookId,
                    EventId = leaveEvent.Id,
                    Type = type,
                    Body = body,
                    NextAttemptAt = now,
                    CreatedAt = now
                },
                cancellationToken);
        }
    }

    /// <summary>Only what changes approved leave. Null for everything else.</summary>
    private static string? TypeOf(LeaveEventType type)
    {
        return type switch
        {
            LeaveEventType.Approved or LeaveEventType.Recorded => "leave.approved",
            LeaveEventType.ShortenedToLastDay or LeaveEventType.DaysReturned => "leave.changed",
            LeaveEventType.CancellationApproved or LeaveEventType.RecordCancelled or LeaveEventType.CancelledAfterLastDay =>
                "leave.cancelled",
            _ => null
        };
    }

    /// <summary>To tell HR at once. The address is checked again for every message, because it can change.</summary>
    private async Task<bool> IsReachableAsync(Uri uri, CancellationToken cancellationToken)
    {
        try
        {
            await addresses.ResolveAsync(uri.IdnHost, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is WebhookAddressException or SocketException or ArgumentException)
        {
            return false;
        }
    }
}
