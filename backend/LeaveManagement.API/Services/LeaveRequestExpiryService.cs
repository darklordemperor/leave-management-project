using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using LeaveManagement.API.Hubs;
using LeaveManagement.API.Notifications;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Services;

public sealed class LeaveRequestExpiryService(
    IServiceScopeFactory scopeFactory,
    IHubContext<NotificationHub> hubContext,
    ILogger<LeaveRequestExpiryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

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
            var dbContext = scope.ServiceProvider.GetRequiredService<LeaveManagementDbContext>();
            var now = DateTime.UtcNow;

            var expiredRequests = await dbContext.LeaveRequests
                .Where(request => request.Status == LeaveRequestStatus.Pending && request.ExpiresAt <= now)
                .ToListAsync(cancellationToken);

            if (expiredRequests.Count == 0)
            {
                return;
            }

            var employeeIds = expiredRequests.Select(request => request.EmployeeId).Distinct().ToArray();
            var profiles = await dbContext.EmployeeProfiles
                .Where(profile => employeeIds.Contains(profile.UserId))
                .ToDictionaryAsync(profile => profile.UserId, cancellationToken);

            var notifications = new List<Notification>();

            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            foreach (var request in expiredRequests)
            {
                request.Status = LeaveRequestStatus.Expired;
                request.UpdatedAt = now;

                if (profiles.TryGetValue(request.EmployeeId, out var profile))
                {
                    RestoreLeaveBalance(profile, request);
                }

                var notification = new Notification
                {
                    Id = Guid.NewGuid(),
                    UserId = request.EmployeeId,
                    Message = $"Your leave request from {request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd} has expired after 30 days without a response.",
                    Type = NotificationType.RequestExpired,
                    IsRead = false,
                    CreatedAt = now,
                    LeaveRequestId = request.Id
                };

                dbContext.Notifications.Add(notification);
                notifications.Add(notification);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            foreach (var notification in notifications)
            {
                await hubContext.Clients
                    .Group(notification.UserId.ToString())
                    .SendAsync("ReceiveNotification", NotificationPayload.FromEntity(notification), cancellationToken);
            }

            logger.LogInformation("Expired {Count} stale leave requests.", expiredRequests.Count);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to process expired leave requests.");
        }
    }

    private static void RestoreLeaveBalance(EmployeeProfile profile, LeaveRequest request)
    {
        var days = request.EndDate.DayNumber - request.StartDate.DayNumber + 1;

        switch (request.LeaveType)
        {
            case LeaveType.Annual:
                profile.AnnualLeaveBalance += days;
                break;
            case LeaveType.Sick:
                profile.SickLeaveBalance += days;
                break;
            case LeaveType.Personal:
                break;
        }
    }
}
