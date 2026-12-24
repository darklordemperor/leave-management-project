using LeaveManagement.API.Auth.Contracts;
using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;

namespace LeaveManagement.API.Auth;

public sealed class AuthService(
    IAuthRepository repository,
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

        var result = await IssueTokensAsync(user, cancellationToken);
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

        var result = await IssueTokensAsync(user, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<AuthResult?> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var refreshTokens = await repository.ListValidRefreshTokensAsync(now, cancellationToken);

        var refreshToken = refreshTokens.SingleOrDefault(token => BCrypt.Net.BCrypt.Verify(rawRefreshToken, token.TokenHash));

        if (refreshToken?.User is null)
        {
            return null;
        }

        refreshToken.IsRevoked = true;
        var result = await IssueTokensAsync(refreshToken.User, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var refreshTokens = await repository.ListActiveRefreshTokensAsync(cancellationToken);

        var refreshToken = refreshTokens.SingleOrDefault(token => BCrypt.Net.BCrypt.Verify(rawRefreshToken, token.TokenHash));

        if (refreshToken is null)
        {
            return;
        }

        refreshToken.IsRevoked = true;
        await repository.SaveChangesAsync(cancellationToken);
    }

    private Task<AuthResult> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var accessToken = tokenService.CreateAccessToken(user);
        var rawRefreshToken = tokenService.CreateRefreshToken();
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(GetRefreshTokenExpiryDays());

        repository.AddRefreshToken(new RefreshToken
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
