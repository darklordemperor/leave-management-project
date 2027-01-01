using LeaveManagement.Identity.Contracts;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Messaging;

namespace LeaveManagement.Leave;

/// <summary>The conversation about a leave request, for everybody who can see the request.</summary>
internal sealed class LeaveCommentService(
    ILeaveCommentRepository repository,
    ILeaveRequestRepository requests,
    ILeaveTypeRepository types,
    IUserDirectory users,
    IOutbox outbox)
{
    /// <summary>Returns null when there is no such request, or the user may not see it.</summary>
    public async Task<Page<LeaveCommentResponse>?> ListAsync(
        Guid leaveRequestId,
        Guid userId,
        UserRole role,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (await requests.FindEmployeeIdAsync(leaveRequestId, cancellationToken) is not { } employeeId
            || !await requests.CanViewAsync(employeeId, userId, role, cancellationToken))
        {
            return null;
        }

        var comments = await repository.ListAsync(leaveRequestId, page, cancellationToken);
        var names = await ListNamesAsync([.. comments.Select(comment => comment.AuthorUserId).Distinct()], cancellationToken);
        return Page<LeaveCommentResponse>.From(
            [.. comments.Select(comment => ToResponse(comment, names, userId))],
            page.Limit,
            comment => new PageCursor(comment.CreatedAt, comment.Id));
    }

    /// <summary>Returns null when there is no such request, or the user may not see it.</summary>
    public async Task<LeaveCommentResponse?> AddAsync(
        Guid leaveRequestId,
        Guid authorId,
        UserRole role,
        string text,
        CancellationToken cancellationToken)
    {
        var request = await requests.FindLeaveRequestAsync(leaveRequestId, cancellationToken);
        if (request is null || !await requests.CanViewAsync(request.EmployeeId, authorId, role, cancellationToken))
        {
            return null;
        }

        var comment = new LeaveComment
        {
            LeaveRequestId = leaveRequestId,
            AuthorUserId = authorId,
            Text = text,
            CreatedAt = DateTime.UtcNow
        };
        repository.Add(comment);
        var type = await types.FindAsync(request.LeaveType, cancellationToken);
        foreach (var recipient in await ListRecipientsAsync(request, authorId, cancellationToken))
        {
            outbox.Add(LeaveEvent.From(
                request, LeaveEventType.CommentAdded, comment.CreatedAt, recipient, type?.ThaiName));
        }

        await repository.SaveChangesAsync(cancellationToken);
        return ToResponse(comment, await ListNamesAsync([authorId], cancellationToken), authorId);
    }

    /// <summary>The employee, who decides, and who wrote before and may still see the request.</summary>
    private async Task<IReadOnlyCollection<Guid>> ListRecipientsAsync(
        LeaveRequest request,
        Guid authorId,
        CancellationToken cancellationToken)
    {
        var recipients = new HashSet<Guid> { request.EmployeeId };
        foreach (var writer in await repository.ListAuthorsAsync(request.Id, cancellationToken))
        {
            if (!recipients.Contains(writer)
                && await users.FindUserAsync(writer, cancellationToken) is { IsActive: true } user
                && await requests.CanViewAsync(request.EmployeeId, writer, user.Role, cancellationToken))
            {
                recipients.Add(writer);
            }
        }

        if (await repository.FindManagerAsync(request.EmployeeId, cancellationToken) is { } managerId)
        {
            recipients.Add(managerId);
        }

        if (recipients.All(recipient => recipient == request.EmployeeId)
            || request is { Status: LeaveRequestStatus.Pending, ManagerApprovedAt: not null })
        {
            recipients.UnionWith(await users.ListActiveUserIdsAsync(UserRole.HRAdmin, cancellationToken));
        }

        recipients.Remove(authorId);
        return recipients;
    }

    /// <summary>HR admins have no profile, so their username has to do.</summary>
    private async Task<Dictionary<Guid, string>> ListNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var names = (await users.GetUsernamesAsync(userIds, cancellationToken)).ToDictionary();
        foreach (var (userId, name) in await requests.ListEmployeeNamesAsync(userIds, cancellationToken))
        {
            names[userId] = name;
        }

        return names;
    }

    private static LeaveCommentResponse ToResponse(
        LeaveComment comment,
        IReadOnlyDictionary<Guid, string> names,
        Guid userId)
    {
        return new LeaveCommentResponse(
            comment.Id,
            names.GetValueOrDefault(comment.AuthorUserId, ""),
            comment.AuthorUserId == userId,
            comment.Text,
            comment.CreatedAt);
    }
}
