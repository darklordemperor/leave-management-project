using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Messaging;
using LeaveManagement.API.Observability;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Data;

public sealed class TransactionRunner(
    LeaveManagementDbContext dbContext,
    OutboxSignal outboxSignal,
    LeaveMetrics metrics) : ITransactionRunner
{
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        var firstAttempt = true;

        return dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            if (!firstAttempt)
            {
                metrics.TransactionRetried();
            }

            firstAttempt = false;

            // Entities of a failed attempt, or read before the locks, would hide the current rows
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(token);
            var result = await work(token);
            await transaction.CommitAsync(token);

            if (dbContext.ChangeTracker.Entries<OutboxEvent>().Any())
            {
                outboxSignal.EventsSaved();
            }

            return result;
        }, cancellationToken);
    }
}
