using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Notifications.Contracts;
using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Notifications;

internal enum RetryResult
{
    Done,
    NotFound,
    FailedAgain
}

/// <summary>Leave events that failed, for HR to try again when the cause is gone.</summary>
internal sealed class DeadLetterService(
    IDeadLetterRepository repository,
    IServiceScopeFactory scopeFactory,
    ILogger<DeadLetterService> logger)
{
    public Task SaveAsync(string? payload, Exception reason, CancellationToken cancellationToken)
    {
        // PostgreSQL cannot store this character, and JSON cannot contain it
        var text = (payload ?? string.Empty).Replace("\0", string.Empty);
        return repository.SaveAsync(
            new DeadLetter
            {
                Id = TryRead(text)?.Id ?? new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16)),
                Payload = text,
                Error = Describe(reason),
                FailedAt = DateTime.UtcNow
            },
            cancellationToken);
    }

    public async Task<Page<DeadLetterResponse>> ListAsync(PageRequest request, CancellationToken cancellationToken)
    {
        var letters = await repository.ListAsync(request, cancellationToken);
        return Page<DeadLetterResponse>.From(
            [.. letters.Select(letter =>
            {
                var leaveEvent = TryRead(letter.Payload);
                return new DeadLetterResponse(
                    letter.Id, leaveEvent?.Type.ToString(), leaveEvent?.StartDate, leaveEvent?.EndDate, letter.Error, letter.FailedAt);
            })],
            request.Limit,
            letter => new PageCursor(letter.FailedAt, letter.Id));
    }

    /// <summary>At once and without Kafka, so HR sees whether it worked. Doing it twice gives one notification.</summary>
    public async Task<RetryResult> RetryAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await repository.FindAsync(id, cancellationToken) is not { } letter)
        {
            return RetryResult.NotFound;
        }

        try
        {
            // Its own scope, so what it failed to save does not get into the error
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<LeaveEventHandler>()
                .HandleAsync(LeaveEvent.FromJson(letter.Payload), cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "The leave event {Id} failed again.", id);
            letter.Error = Describe(ex);
            letter.FailedAt = DateTime.UtcNow;
            await repository.SaveAsync(letter, cancellationToken);
            return RetryResult.FailedAgain;
        }

        await repository.DeleteAsync(id, cancellationToken);
        return RetryResult.Done;
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        return repository.DeleteAsync(id, cancellationToken);
    }

    private static LeaveEvent? TryRead(string payload)
    {
        try
        {
            return LeaveEvent.FromJson(payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Describe(Exception reason)
    {
        var message = reason.GetBaseException().Message.Replace("\0", string.Empty);
        return message.Length > DeadLetter.MaxErrorLength ? message[..DeadLetter.MaxErrorLength] : message;
    }
}
