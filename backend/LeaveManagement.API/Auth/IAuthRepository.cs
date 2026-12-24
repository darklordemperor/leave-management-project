using LeaveManagement.API.Domain.Entities;

namespace LeaveManagement.API.Auth;

public interface IAuthRepository
{
    Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken);

    Task<User?> FindUserByUsernameAsync(string username, CancellationToken cancellationToken);

    Task<User?> FindManagerByUsernameAsync(string username, CancellationToken cancellationToken);

    /// <summary>
    /// Revokes a valid token and returns its user, or null. Of simultaneous calls with the same token only one succeeds.
    /// </summary>
    Task<User?> UseRefreshTokenAsync(string tokenHash, DateTime now, CancellationToken cancellationToken);

    Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken);

    void AddUser(User user);

    void AddManagerProfile(ManagerProfile profile);

    void AddEmployeeProfile(EmployeeProfile profile);

    void AddRefreshToken(RefreshToken refreshToken);

    /// <summary>Saves, or returns false when someone else registered the username meanwhile.</summary>
    Task<bool> TrySaveNewUserAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
