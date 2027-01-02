using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Leave;

/// <summary>Requests that employees and managers finish later. The rules of leave only count when they send it.</summary>
internal sealed class LeaveDraftService(
    ILeaveDraftRepository repository,
    ILeaveRequestRepository requests,
    ITransactionRunner transactions)
{
    public const string Invalid = "The draft has an unknown half-day option, or a text that is too long";
    public static readonly string TooMany = $"There can be at most {LeaveDraft.MaxPerEmployee} drafts";

    public async Task<IReadOnlyList<LeaveDraftResponse>> ListAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return [.. (await repository.ListAsync(employeeId, cancellationToken)).Select(ToResponse)];
    }

    public async Task<LeaveOperationResult<LeaveDraftResponse>> CreateAsync(
        Guid employeeId,
        SaveLeaveDraftRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryReadHalfDay(request, out var halfDay))
        {
            return LeaveOperationResult<LeaveDraftResponse>.BadRequest(Invalid);
        }

        return await transactions.RunAsync(async token =>
        {
            // The lock makes simultaneous requests of one employee wait here, so the count stays true
            if (await requests.LockEmployeeProfileAsync(employeeId, token) is null)
            {
                return LeaveOperationResult<LeaveDraftResponse>.Forbidden();
            }

            if ((await repository.ListAsync(employeeId, token)).Count >= LeaveDraft.MaxPerEmployee)
            {
                return LeaveOperationResult<LeaveDraftResponse>.BadRequest(TooMany);
            }

            var draft = new LeaveDraft { Id = Guid.CreateVersion7(), EmployeeId = employeeId };
            Change(draft, request, halfDay);
            repository.Add(draft);
            await repository.SaveChangesAsync(token);
            return LeaveOperationResult<LeaveDraftResponse>.Success(ToResponse(draft));
        }, cancellationToken);
    }

    public async Task<LeaveOperationResult<LeaveDraftResponse>> UpdateAsync(
        Guid employeeId,
        Guid id,
        SaveLeaveDraftRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryReadHalfDay(request, out var halfDay))
        {
            return LeaveOperationResult<LeaveDraftResponse>.BadRequest(Invalid);
        }

        if (await repository.FindAsync(employeeId, id, cancellationToken) is not { } draft)
        {
            return LeaveOperationResult<LeaveDraftResponse>.NotFound();
        }

        Change(draft, request, halfDay);
        await repository.SaveChangesAsync(cancellationToken);
        return LeaveOperationResult<LeaveDraftResponse>.Success(ToResponse(draft));
    }

    public Task<bool> DeleteAsync(Guid employeeId, Guid id, CancellationToken cancellationToken)
    {
        return repository.DeleteAsync(employeeId, id, cancellationToken);
    }

    private static bool TryReadHalfDay(SaveLeaveDraftRequest request, out HalfDayPart halfDay)
    {
        halfDay = HalfDayPart.Full;
        return (string.IsNullOrWhiteSpace(request.HalfDay)
                || (Enum.TryParse(request.HalfDay, ignoreCase: true, out halfDay) && Enum.IsDefined(halfDay)))
               && (request.Reason?.Length ?? 0) <= LeaveRequest.MaxReasonLength
               && (request.LeaveType?.Length ?? 0) <= LeaveTypeDefinition.MaxNameLength;
    }

    private static void Change(LeaveDraft draft, SaveLeaveDraftRequest request, HalfDayPart halfDay)
    {
        draft.LeaveType = string.IsNullOrWhiteSpace(request.LeaveType) ? null : request.LeaveType.Trim();
        draft.StartDate = request.StartDate;
        draft.EndDate = request.EndDate;
        draft.HalfDay = halfDay;
        draft.Reason = request.Reason ?? string.Empty;
        draft.UpdatedAt = DateTime.UtcNow;
    }

    private static LeaveDraftResponse ToResponse(LeaveDraft draft)
    {
        return new LeaveDraftResponse(
            draft.Id, draft.LeaveType, draft.StartDate, draft.EndDate, draft.HalfDay.ToString(), draft.Reason, draft.UpdatedAt);
    }
}
