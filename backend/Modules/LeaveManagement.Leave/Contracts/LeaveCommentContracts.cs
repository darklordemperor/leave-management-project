namespace LeaveManagement.Leave.Contracts;

/// <summary>A comment on a leave request.</summary>
/// <param name="Id">Identifier of the comment.</param>
/// <param name="AuthorName">First and last name, or the username of an HR admin.</param>
/// <param name="IsOwn">Whether the user who asks wrote it.</param>
/// <param name="Text">What they wrote.</param>
/// <param name="CreatedAt">UTC time of the comment.</param>
public sealed record LeaveCommentResponse(Guid Id, string AuthorName, bool IsOwn, string Text, DateTime CreatedAt);

/// <summary>Request to write a comment.</summary>
public sealed record AddLeaveCommentRequest(string Text);
