using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LeaveManagement.API.Auth;

public sealed class AuthRepository(LeaveManagementDbContext dbContext) : IAuthRepository
{
    public Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken)
    {
        return dbContext.Users.AnyAsync(user => user.Username == username, cancellationToken);
    }

    public Task<User?> FindUserByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        return dbContext.Users.SingleOrDefaultAsync(user => user.Username == username, cancellationToken);
    }

    public Task<User?> FindManagerByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        return dbContext.Users.SingleOrDefaultAsync(
            user => user.Username == username && user.Role == UserRole.Manager,
            cancellationToken);
    }

    public async Task<User?> UseRefreshTokenAsync(string tokenHash, DateTime now, CancellationToken cancellationToken)
    {
        var revoked = await dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash && !token.IsRevoked && token.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken);

        return revoked == 0
            ? null
            : await dbContext.RefreshTokens
                .Where(token => token.TokenHash == tokenHash)
                .Select(token => token.User)
                .SingleAsync(cancellationToken);
    }

    public Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken)
    {
        return dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken);
    }

    public void AddUser(User user)
    {
        dbContext.Users.Add(user);
    }

    public void AddManagerProfile(ManagerProfile profile)
    {
        dbContext.ManagerProfiles.Add(profile);
    }

    public void AddEmployeeProfile(EmployeeProfile profile)
    {
        dbContext.EmployeeProfiles.Add(profile);
    }

    public void AddRefreshToken(RefreshToken refreshToken)
    {
        dbContext.RefreshTokens.Add(refreshToken);
    }

    public async Task<bool> TrySaveNewUserAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_Users_Username"
        })
        {
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
