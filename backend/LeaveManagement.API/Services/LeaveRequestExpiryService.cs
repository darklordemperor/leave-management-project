using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.LeaveRequests;
using LeaveManagement.API.Messaging;
using LeaveManagement.API.Observability;

namespace LeaveManagement.API.Services;

public sealed class LeaveRequestExpiryService(
    IServiceScopeFactory scopeFactory,
    LeaveMetrics metrics,
    ILogger<LeaveRequestExpiryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>Employees per transaction: small enough that nobody waits long for the locks.</summary>
    private const int BatchSize = 100;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ProcessExpiredRequestsAsync(stoppingToken);
        }
    }

    public async Task ProcessExpiredRequestsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<ILeaveRequestRepository>();
            var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
            var now = DateTime.UtcNow;

            while (true)
            {
                var employeeIds = await repository.ListEmployeesWithExpiredPendingAsync(now, BatchSize, cancellationToken);
                if (employeeIds.Count == 0)
                {
                    return;
                }

                var expired = await transactions.RunAsync(
                    token => ExpireAsync(repository, outbox, employeeIds, now, token), cancellationToken);

                metrics.Operation("expire", LeaveOperationStatus.Success, expired);
                logger.LogInformation("Expired {Count} stale leave requests.", expired);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            metrics.ExpiryFailed();
            logger.LogError(ex, "Failed to process expired leave requests.");
        }
    }

    /// <summary>Requests that were decided while this waited for the locks are no longer pending and stay as they are.</summary>
    private static async Task<int> ExpireAsync(
        ILeaveRequestRepository repository,
        IOutboxRepository outbox,
        IReadOnlyCollection<Guid> employeeIds,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var profiles = await repository.LockEmployeeProfilesAsync(employeeIds, cancellationToken);
        var expiredRequests = await repository.LockExpiredPendingAsync(employeeIds, now, cancellationToken);

        foreach (var request in expiredRequests)
        {
            request.Status = LeaveRequestStatus.Expired;
            request.UpdatedAt = now;

            if (profiles.TryGetValue(request.EmployeeId, out var profile))
            {
                profile.GiveLeaveBack(request.LeaveType, request.Days);
            }

            outbox.Add(LeaveEvent.From(request, LeaveEventType.Expired, now));
        }

        await repository.SaveChangesAsync(cancellationToken);
        return expiredRequests.Count;
    }
}
