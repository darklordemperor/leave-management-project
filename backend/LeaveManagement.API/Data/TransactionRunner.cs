using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Data;

public sealed class TransactionRunner(LeaveManagementDbContext dbContext) : ITransactionRunner
{
    public Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        return dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            // Entities of a failed attempt, or read before the locks, would hide the current rows
            dbContext.ChangeTracker.Clear();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(token);
            var result = await work(token);
            await transaction.CommitAsync(token);
            return result;
        }, cancellationToken);
    }
}
