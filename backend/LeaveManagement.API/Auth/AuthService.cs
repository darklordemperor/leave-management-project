using LeaveManagement.API.Auth.Contracts;
using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Auth;

public sealed class AuthService(
    LeaveManagementDbContext dbContext,
    TokenService tokenService,
    IConfiguration configuration)
{
    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RegisterKey))
        {
            throw new BadHttpRequestException("Register key is required.");
        }

        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || role is UserRole.HRAdmin)
        {
            throw new BadHttpRequestException("Role must be Manager or Employee.");
        }

        if (await dbContext.Users.AnyAsync(user => user.Username == request.Username, cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        var now = DateTime.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = request.Username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = role,
            RegisterKey = request.RegisterKey,
            CreatedAt = now
        };

        dbContext.Users.Add(user);

        if (role == UserRole.Manager)
        {
            dbContext.ManagerProfiles.Add(new ManagerProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                FirstName = request.FirstName,
                LastName = request.LastName,
                Department = request.Department
            });
        }
        else
        {
            dbContext.EmployeeProfiles.Add(new EmployeeProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                FirstName = request.FirstName,
                LastName = request.LastName,
                Department = request.Department,
                AnnualLeaveBalance = 10,
                SickLeaveBalance = 5,
                JoinedAt = now
            });
        }

        var result = await IssueTokensAsync(user, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<AuthResult?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.SingleOrDefaultAsync(user => user.Username == request.Username, cancellationToken);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return null;
        }

        var result = await IssueTokensAsync(user, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<AuthResult?> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var refreshTokens = await dbContext.RefreshTokens
            .Include(token => token.User)
            .Where(token => !token.IsRevoked && token.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        var refreshToken = refreshTokens.SingleOrDefault(token => BCrypt.Net.BCrypt.Verify(rawRefreshToken, token.TokenHash));

        if (refreshToken?.User is null)
        {
            return null;
        }

        refreshToken.IsRevoked = true;
        var result = await IssueTokensAsync(refreshToken.User, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var refreshTokens = await dbContext.RefreshTokens
            .Where(token => !token.IsRevoked)
            .ToListAsync(cancellationToken);

        var refreshToken = refreshTokens.SingleOrDefault(token => BCrypt.Net.BCrypt.Verify(rawRefreshToken, token.TokenHash));

        if (refreshToken is null)
        {
            return;
        }

        refreshToken.IsRevoked = true;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private Task<AuthResult> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var accessToken = tokenService.CreateAccessToken(user);
        var rawRefreshToken = tokenService.CreateRefreshToken();
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(GetRefreshTokenExpiryDays());

        dbContext.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = BCrypt.Net.BCrypt.HashPassword(rawRefreshToken),
            ExpiresAt = refreshTokenExpiresAt,
            IsRevoked = false,
            CreatedAt = DateTime.UtcNow
        });

        return Task.FromResult(new AuthResult(accessToken, rawRefreshToken, refreshTokenExpiresAt));
    }

    private int GetRefreshTokenExpiryDays()
    {
        return int.TryParse(configuration["REFRESH_TOKEN_EXPIRY_DAYS"], out var days) ? days : 7;
    }
}
