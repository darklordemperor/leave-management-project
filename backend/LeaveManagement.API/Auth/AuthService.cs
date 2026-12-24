using LeaveManagement.API.Auth.Contracts;
using LeaveManagement.API.Data;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;

namespace LeaveManagement.API.Auth;

public sealed class AuthService(
    IAuthRepository repository,
    ITransactionRunner transactions,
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

        if (await repository.UsernameExistsAsync(request.Username, cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        var managerId = await ResolveManagerIdAsync(request, role, cancellationToken);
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

        repository.AddUser(user);

        if (role == UserRole.Manager)
        {
            repository.AddManagerProfile(new ManagerProfile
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
            repository.AddEmployeeProfile(new EmployeeProfile
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                FirstName = request.FirstName,
                LastName = request.LastName,
                Department = request.Department,
                ManagerId = managerId,
                AnnualLeaveBalance = 10,
                SickLeaveBalance = 5,
                JoinedAt = now
            });
        }

        var result = IssueTokens(user);
        if (!await repository.TrySaveNewUserAsync(cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        return result;
    }

    private async Task<Guid?> ResolveManagerIdAsync(
        RegisterRequest request,
        UserRole role,
        CancellationToken cancellationToken)
    {
        if (role != UserRole.Employee || string.IsNullOrWhiteSpace(request.ManagerUsername))
        {
            return null;
        }

        var manager = await repository.FindManagerByUsernameAsync(request.ManagerUsername.Trim(), cancellationToken);
        if (manager is null)
        {
            throw new BadHttpRequestException("Manager username was not found.");
        }

        return manager.Id;
    }

    public async Task<AuthResult?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByUsernameAsync(request.Username, cancellationToken);

        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return null;
        }

        var result = IssueTokens(user);
        await repository.SaveChangesAsync(cancellationToken);
        return result;
    }

    public Task<AuthResult?> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async token =>
        {
            var tokenHash = TokenService.HashRefreshToken(rawRefreshToken);
            var user = await repository.UseRefreshTokenAsync(tokenHash, DateTime.UtcNow, token);
            if (user is null)
            {
                return null;
            }

            var result = IssueTokens(user);
            await repository.SaveChangesAsync(token);
            return result;
        }, cancellationToken);
    }

    public Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        return repository.RevokeRefreshTokenAsync(TokenService.HashRefreshToken(rawRefreshToken), cancellationToken);
    }

    private AuthResult IssueTokens(User user)
    {
        var accessToken = tokenService.CreateAccessToken(user);
        var rawRefreshToken = tokenService.CreateRefreshToken();
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(GetRefreshTokenExpiryDays());

        repository.AddRefreshToken(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = TokenService.HashRefreshToken(rawRefreshToken),
            ExpiresAt = refreshTokenExpiresAt,
            IsRevoked = false,
            CreatedAt = DateTime.UtcNow
        });

        return new AuthResult(accessToken, rawRefreshToken, refreshTokenExpiresAt);
    }

    private int GetRefreshTokenExpiryDays()
    {
        return int.TryParse(configuration["REFRESH_TOKEN_EXPIRY_DAYS"], out var days) ? days : 7;
    }
}
