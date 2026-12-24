using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.LeaveRequests;
using LeaveManagement.API.Notifications;
using LeaveManagement.API.Observability;
using Microsoft.AspNetCore.SignalR;

namespace LeaveManagement.API.Services;

public sealed class LeaveRequestExpiryService(
    IServiceScopeFactory scopeFactory,
    IHubContext<NotificationHub> hubContext,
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
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
            var now = DateTime.UtcNow;

            while (true)
            {
                var employeeIds = await repository.ListEmployeesWithExpiredPendingAsync(now, BatchSize, cancellationToken);
                if (employeeIds.Count == 0)
                {
                    return;
                }

                var notifications = await transactions.RunAsync(
                    token => ExpireAsync(repository, employeeIds, now, token), cancellationToken);

                foreach (var notification in notifications)
                {
                    await hubContext.Clients
                        .Group(notification.UserId.ToString())
                        .SendAsync("ReceiveNotification", NotificationPayload.FromEntity(notification), cancellationToken);
                }

                metrics.Operation("expire", LeaveOperationStatus.Success, notifications.Count);
                logger.LogInformation("Expired {Count} stale leave requests.", notifications.Count);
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
    private static async Task<IReadOnlyList<Notification>> ExpireAsync(
        ILeaveRequestRepository repository,
        IReadOnlyCollection<Guid> employeeIds,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var profiles = await repository.LockEmployeeProfilesAsync(employeeIds, cancellationToken);
        var expiredRequests = await repository.LockExpiredPendingAsync(employeeIds, now, cancellationToken);
        List<Notification> notifications = [];

        foreach (var request in expiredRequests)
        {
            request.Status = LeaveRequestStatus.Expired;
            request.UpdatedAt = now;

            if (profiles.TryGetValue(request.EmployeeId, out var profile))
            {
                profile.GiveLeaveBack(request.LeaveType, request.Days);
            }

            var notification = new Notification
            {
                Id = Guid.NewGuid(),
                UserId = request.EmployeeId,
                Message = $"Your leave request from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd} has expired after {GetExpiryWindowDays(request)} days without a response.",
                Type = NotificationType.RequestExpired,
                IsRead = false,
                CreatedAt = now,
                LeaveRequestId = request.Id
            };

            repository.AddNotification(notification);
            notifications.Add(notification);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return notifications;
    }

    // Uses the window stamped on the request at creation, so a later LEAVE_REQUEST_EXPIRE_DAYS change does not misreport it.
    private static int GetExpiryWindowDays(LeaveRequest request) =>
        (int)Math.Round((request.ExpiresAt - request.CreatedAt).TotalDays);
}
