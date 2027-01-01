using System.Security.Cryptography;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Identity;

internal sealed class AuthService(
    IAuthRepository repository,
    IEnumerable<INewUserHandler> newUserHandlers,
    IEnumerable<IUserStatusHandler> userStatusHandlers,
    ITransactionRunner transactions,
    TokenService tokenService,
    IConfiguration configuration,
    IHostEnvironment environment,
    TwoFactorService twoFactor,
    ILogger<AuthService> logger) : IInvitationService, IPasswordAdminService, ILoginAuditService, IUserAccountAdminService, IPasswordVerifier
{
    /// <summary>Two tabs may refresh at the same moment, and an answer may get lost. That is no theft.</summary>
    internal static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    public async Task<InvitationResponse> CreateAsync(
        Guid hrAdminUserId,
        CreateInvitationRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || role is UserRole.HRAdmin)
        {
            throw new BadHttpRequestException("Role must be Manager or Employee.");
        }

        var expiresInDays = request.ExpiresInDays ?? 7;
        if (expiresInDays is < 1 or > 90)
        {
            throw new BadHttpRequestException("ExpiresInDays must be between 1 and 90.");
        }

        Guid? managerId = null;
        string? managerUsername = null;
        if (role == UserRole.Employee && !string.IsNullOrWhiteSpace(request.ManagerUsername))
        {
            var manager = await repository.FindManagerByUsernameAsync(request.ManagerUsername.Trim(), cancellationToken);
            if (manager is null)
            {
                throw new BadHttpRequestException("Manager username was not found.");
            }

            managerId = manager.Id;
            managerUsername = manager.Username;
        }

        var now = DateTime.UtcNow;
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            Code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            Role = role,
            ManagerId = managerId,
            CreatedByUserId = hrAdminUserId,
            CreatedAt = now,
            ExpiresAt = now.AddDays(expiresInDays)
        };

        repository.AddInvitation(invitation);
        await repository.SaveChangesAsync(cancellationToken);

        return new InvitationResponse(
            invitation.Id,
            invitation.Code,
            invitation.Role.ToString(),
            managerUsername,
            invitation.CreatedAt,
            invitation.ExpiresAt,
            invitation.UsedAt);
    }

    public async Task<Page<InvitationResponse>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var result = await repository.ListInvitationsAsync(page, cancellationToken);
        var managerIds = result.Items
            .Where(i => i.ManagerId.HasValue)
            .Select(i => i.ManagerId!.Value)
            .Distinct()
            .ToArray();
        var usernames = await repository.FindUsernamesAsync(managerIds, cancellationToken);

        var items = result.Items
            .Select(i => new InvitationResponse(
                i.Id,
                i.Code,
                i.Role.ToString(),
                i.ManagerId.HasValue && usernames.TryGetValue(i.ManagerId.Value, out var name) ? name : null,
                i.CreatedAt,
                i.ExpiresAt,
                i.UsedAt))
            .ToList();

        return new Page<InvitationResponse>(items, result.NextCursor);
    }

    public Task<bool> DeleteAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        return repository.DeleteUnusedInvitationAsync(invitationId, cancellationToken);
    }

    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RegisterKey))
        {
            throw new BadHttpRequestException("Invitation code is required.");
        }

        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || role is UserRole.HRAdmin)
        {
            throw new BadHttpRequestException("Role must be Manager or Employee.");
        }

        var code = request.RegisterKey.Trim();
        var invitation = await repository.FindInvitationByCodeAsync(code, cancellationToken);
        var now = DateTime.UtcNow;

        if (invitation is null || invitation.UsedAt is not null || invitation.ExpiresAt <= now)
        {
            throw new BadHttpRequestException("Invitation code is invalid or expired.");
        }

        if (invitation.Role != role)
        {
            throw new BadHttpRequestException($"This invitation is only valid for the {invitation.Role} role.");
        }

        if (await repository.UsernameExistsAsync(request.Username, cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        // The manager of an old invitation may be deactivated by now: HR assigns another one later
        var managerId = invitation.ManagerId is not { } invitedBy
            ? await ResolveManagerIdAsync(request, role, cancellationToken)
            : await repository.IsActiveAsync(invitedBy, cancellationToken) ? invitedBy : null;
        var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

        return await transactions.RunAsync(async token =>
        {
            var userId = Guid.NewGuid();
            if (!await repository.TryConsumeInvitationAsync(invitation.Id, userId, now, token))
            {
                throw new BadHttpRequestException("Invitation code is invalid or expired.");
            }

            var user = new User
            {
                Id = userId,
                Username = request.Username,
                PasswordHash = passwordHash,
                Role = role,
                RegisterKey = code,
                CreatedAt = now
            };

            repository.AddUser(user);

            var newUser = new NewUser(
                user.Id, role, request.FirstName, request.LastName, request.Department, managerId, now);
            foreach (var handler in newUserHandlers)
            {
                await handler.HandleAsync(newUser, token);
            }

            var result = IssueTokens(user);
            if (!await repository.TrySaveNewUserAsync(token))
            {
                throw new BadHttpRequestException("Username already exists.");
            }

            return result;
        }, cancellationToken);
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

    public async Task<Page<LoginAttemptResponse>> ListLoginHistoryAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var result = await repository.ListLoginAttemptsAsync(page, cancellationToken);
        return new Page<LoginAttemptResponse>(
            [.. result.Items.Select(a => new LoginAttemptResponse(
                a.Id, a.Username, a.Succeeded, a.FailureReason, a.IpAddress, a.CreatedAt))],
            result.NextCursor);
    }

    public async Task<LoginOutcome> LoginAsync(
        LoginRequest request,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var user = await repository.FindUserByUsernameAsync(request.Username, cancellationToken);

        if (user is null)
        {
            return await RefuseAsync(LoginStatus.InvalidCredentials, "UnknownUser");
        }

        if (user.LockoutEndUtc > now)
        {
            return await RefuseAsync(LoginStatus.Locked, "AccountLocked");
        }

        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return CountFailure(user, now, configuration)
                ? await RefuseAsync(LoginStatus.Locked, "AccountLocked")
                : await RefuseAsync(LoginStatus.InvalidCredentials, "InvalidPassword");
        }

        // After the password check, so nobody else learns that the account exists and is deactivated
        if (!user.IsActive)
        {
            return await RefuseAsync(LoginStatus.Deactivated, "AccountDeactivated");
        }

        if (user.TwoFactorEnabledAt is not null)
        {
            if (string.IsNullOrWhiteSpace(request.Code))
            {
                return new LoginOutcome(LoginStatus.TwoFactorRequired);
            }

            if (!await twoFactor.VerifyAsync(user, request.Code, cancellationToken))
            {
                return CountFailure(user, now, configuration)
                    ? await RefuseAsync(LoginStatus.Locked, "AccountLocked")
                    : await RefuseAsync(LoginStatus.TwoFactorInvalid, "InvalidTwoFactorCode");
            }
        }

        if (user.PasswordHash == IdentityModel.SeedPasswordHash && !environment.IsLocal())
        {
            if (string.IsNullOrEmpty(request.NewPassword))
            {
                return new LoginOutcome(LoginStatus.PasswordChangeRequired);
            }

            var problem = request.NewPassword == request.Password
                ? "Choose a password that is different from the current one."
                : CheckNewPassword(request.NewPassword);
            if (problem is not null)
            {
                return new LoginOutcome(LoginStatus.PasswordChangeRequired, Problem: problem);
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
            // Somebody else may have used the published password before
            await repository.RevokeAllRefreshTokensForUserAsync(user.Id, cancellationToken);
        }

        user.FailedLoginAttempts = 0;
        user.LockoutEndUtc = null;
        AddAttempt(succeeded: true, reason: null);
        var tokens = IssueTokens(user);
        await repository.SaveChangesAsync(cancellationToken);
        return new LoginOutcome(LoginStatus.SignedIn, tokens);

        async Task<LoginOutcome> RefuseAsync(LoginStatus status, string reason)
        {
            AddAttempt(succeeded: false, reason);
            await repository.SaveChangesAsync(cancellationToken);
            return new LoginOutcome(status);
        }

        void AddAttempt(bool succeeded, string? reason)
        {
            repository.AddLoginAttempt(new LoginAttempt
            {
                Id = Guid.NewGuid(),
                Username = user?.Username ?? request.Username,
                UserId = user?.Id,
                Succeeded = succeeded,
                FailureReason = reason,
                IpAddress = ipAddress,
                CreatedAt = now
            });
        }
    }

    /// <summary>Returns true when this failure locks the account.</summary>
    internal static bool CountFailure(User user, DateTime now, IConfiguration configuration)
    {
        user.FailedLoginAttempts++;
        var threshold = int.TryParse(configuration["LOGIN_LOCKOUT_THRESHOLD"], out var t) ? t : 5;
        if (user.FailedLoginAttempts < threshold)
        {
            return false;
        }

        user.LockoutEndUtc = now.AddMinutes(int.TryParse(configuration["LOGIN_LOCKOUT_MINUTES"], out var m) ? m : 15);
        return true;
    }

    /// <summary>
    /// Replaces a valid token. One that was replaced before is in two hands, and nobody knows which are those of the user,
    /// so it ends the session for both.
    /// </summary>
    public Task<AuthResult?> RefreshAsync(string rawRefreshToken, string? ipAddress, CancellationToken cancellationToken)
    {
        return transactions.RunAsync(async cancellation =>
        {
            var now = DateTime.UtcNow;
            var token = await repository.LockRefreshTokenAsync(TokenService.HashRefreshToken(rawRefreshToken), cancellation);
            if (token?.RotatedAt + ReuseGrace < now
                && await repository.RevokeRefreshTokenFamilyAsync(token!.FamilyId, cancellation))
            {
                logger.LogWarning("A used refresh token of user {UserId} came back, so the session ended.", token.UserId);
                repository.AddLoginAttempt(new LoginAttempt
                {
                    Id = Guid.NewGuid(),
                    Username = token.User!.Username,
                    UserId = token.UserId,
                    Succeeded = false,
                    FailureReason = "RefreshTokenReused",
                    IpAddress = ipAddress,
                    CreatedAt = now
                });
                await repository.SaveChangesAsync(cancellation);
                return null;
            }

            if (token is not { IsRevoked: false, User: { IsActive: true } user } || token.ExpiresAt <= now)
            {
                return null;
            }

            token.IsRevoked = true;
            token.RotatedAt = now;
            var result = IssueTokens(user, token.FamilyId);
            await repository.SaveChangesAsync(cancellation);
            return result;
        }, cancellationToken);
    }

    public Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        return repository.RevokeRefreshTokenAsync(TokenService.HashRefreshToken(rawRefreshToken), cancellationToken);
    }

    public Task LogoutAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        return repository.RevokeAllRefreshTokensForUserAsync(userId, cancellationToken);
    }

    public async Task<string?> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        if (CheckNewPassword(request.NewPassword) is { } weak)
        {
            return weak;
        }

        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
        {
            return "Current password is incorrect.";
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await repository.SaveChangesAsync(cancellationToken);
        await repository.DeletePasswordResetAsync(userId, cancellationToken);
        await repository.RevokeAllRefreshTokensForUserAsync(userId, cancellationToken);
        return null;
    }

    public async Task<(bool Found, string? Error)> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken)
    {
        if (CheckNewPassword(newPassword) is { } weak)
        {
            return (true, weak);
        }

        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return (false, null);
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await repository.SaveChangesAsync(cancellationToken);
        await repository.DeletePasswordResetAsync(userId, cancellationToken);
        await repository.RevokeAllRefreshTokensForUserAsync(userId, cancellationToken);
        return (true, null);
    }

    public async Task<bool> VerifyPasswordAsync(Guid userId, string? password, CancellationToken cancellationToken)
    {
        return !string.IsNullOrEmpty(password)
               && await repository.FindUserByIdAsync(userId, cancellationToken) is { } user
               && BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
    }

    internal static string? CheckNewPassword(string? password)
    {
        return string.IsNullOrWhiteSpace(password) || password.Length < 8
            ? "New password must be at least 8 characters."
            : null;
    }

    public async Task<(bool Found, string? Error)> SetActiveStatusAsync(
        Guid actorUserId,
        Guid targetUserId,
        SetUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.IsActive && actorUserId == targetUserId)
        {
            return (true, "You cannot deactivate your own account.");
        }

        User? replacement = null;
        if (!request.IsActive && !string.IsNullOrWhiteSpace(request.ReplacementManagerUsername))
        {
            replacement = await repository.FindManagerByUsernameAsync(
                request.ReplacementManagerUsername.Trim(), cancellationToken);
            if (replacement is null || replacement.Id == targetUserId)
            {
                return (true, "Manager username was not found.");
            }
        }

        return await transactions.RunAsync<(bool, string?)>(async token =>
        {
            var user = await repository.FindUserByIdAsync(targetUserId, token);
            if (user is null)
            {
                return (false, null);
            }

            if (user.IsActive == request.IsActive)
            {
                return (true, null);
            }

            var now = DateTime.UtcNow;
            var change = new UserStatusChange(
                actorUserId, user.Id, user.Username, user.Role, request.IsActive, replacement?.Id, replacement?.Username, now);
            foreach (var handler in userStatusHandlers)
            {
                if (await handler.HandleAsync(change, token) is { } refused)
                {
                    return (true, refused);
                }
            }

            user.IsActive = request.IsActive;
            user.DeactivatedAt = request.IsActive ? null : now;
            await repository.SaveChangesAsync(token);

            if (!request.IsActive)
            {
                await repository.RevokeAllRefreshTokensForUserAsync(targetUserId, token);
            }

            return (true, null);
        }, cancellationToken);
    }

    public Task<bool> ResetTwoFactorAsync(Guid targetUserId, CancellationToken cancellationToken)
    {
        return twoFactor.ResetAsync(targetUserId, cancellationToken);
    }

    public async Task<bool> UnlockAccountAsync(Guid targetUserId, CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByIdAsync(targetUserId, cancellationToken);
        if (user is null)
        {
            return false;
        }

        user.FailedLoginAttempts = 0;
        user.LockoutEndUtc = null;
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <param name="user">Who gets them.</param>
    /// <param name="familyId">The session that goes on, or null for a new one.</param>
    private AuthResult IssueTokens(User user, Guid? familyId = null)
    {
        var id = Guid.NewGuid();
        var accessToken = tokenService.CreateAccessToken(user);
        var rawRefreshToken = tokenService.CreateRefreshToken();
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(GetRefreshTokenExpiryDays());

        repository.AddRefreshToken(new RefreshToken
        {
            Id = id,
            UserId = user.Id,
            FamilyId = familyId ?? id,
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
