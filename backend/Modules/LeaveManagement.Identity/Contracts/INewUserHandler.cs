namespace LeaveManagement.Identity.Contracts;

/// <summary>A user who is just registering.</summary>
/// <param name="Id">Identifier of the user.</param>
/// <param name="Role">Manager or employee.</param>
/// <param name="FirstName">First name.</param>
/// <param name="LastName">Last name.</param>
/// <param name="Department">Department.</param>
/// <param name="ManagerId">User identifier of the manager of an employee.</param>
/// <param name="RegisteredAt">Time in UTC.</param>
public sealed record NewUser(
    Guid Id,
    UserRole Role,
    string FirstName,
    string LastName,
    string Department,
    Guid? ManagerId,
    DateTime RegisteredAt);

/// <summary>
/// For modules that keep data about every user. What they add is saved together with the user, or not at all, so they must
/// not save by themselves.
/// </summary>
public interface INewUserHandler
{
    Task HandleAsync(NewUser user, CancellationToken cancellationToken);
}
