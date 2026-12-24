using LeaveManagement.API.Domain.Entities;

namespace LeaveManagement.API.Auth;

public interface IAuthRepository
{
    Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken);

    Task<User?> FindUserByUsernameAsync(string username, CancellationToken cancellationToken);

    Task<User?> FindManagerByUsernameAsync(string username, CancellationToken cancellationToken);

    Task<IReadOnlyList<RefreshToken>> ListValidRefreshTokensAsync(DateTime now, CancellationToken cancellationToken);

    Task<IReadOnlyList<RefreshToken>> ListActiveRefreshTokensAsync(CancellationToken cancellationToken);

    void AddUser(User user);

    void AddManagerProfile(ManagerProfile profile);

    void AddEmployeeProfile(EmployeeProfile profile);

    void AddRefreshToken(RefreshToken refreshToken);

    /// <summary>Saves, or returns false when someone else registered the username meanwhile.</summary>
    Task<bool> TrySaveNewUserAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
