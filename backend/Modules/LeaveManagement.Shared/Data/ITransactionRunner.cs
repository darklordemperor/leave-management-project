namespace LeaveManagement.Shared.Data;

public interface ITransactionRunner
{
    /// <summary>
    /// Runs the work in one transaction, and all of it again when PostgreSQL ends it because of a deadlock or a lost
    /// connection. So the work must read what it needs itself, and must not do anything that a rollback cannot undo.
    /// </summary>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
