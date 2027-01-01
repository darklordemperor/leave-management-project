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
    IEnumerable<IUserRoleHandler> userRoleHandlers,
    IDepartmentDirectory departments,
    ITransactionRunner transactions,
    TokenService tokenService,
    IConfiguration configuration,
    IHostEnvironment environment,
    TwoFactorService twoFactor,
    ILogger<AuthService> logger) : IInvitationService, IPasswordAdminService, ILoginAuditService, IUserAccountAdminService, IPasswordVerifier
{
    /// <summary>Two tabs may refresh at the same moment, and an answer may get lost. That is no theft.</summary>
    internal static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    private const string InvalidRole = "Role must be HRAdmin, Manager, or Employee.";
    private const string ManagerNotFound = "Manager username was not found.";

    public async Task<InvitationResponse> CreateAsync(
        Guid hrAdminUserId,
        CreateInvitationRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || !Enum.IsDefined(role))
        {
            throw new BadHttpRequestException(InvalidRole);
        }

        var name = request.Name?.Trim();
        if (name?.Length > InvitationFile.MaxNameLength)
        {
            throw new BadHttpRequestException($"The name needs 1 to {InvitationFile.MaxNameLength} characters.");
        }

        var expiresInDays = CheckExpiry(request.ExpiresInDays);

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

        var invitation = AddInvitation(
            hrAdminUserId, role, managerId, string.IsNullOrEmpty(name) ? null : name, DateTime.UtcNow, expiresInDays);
        await repository.SaveChangesAsync(cancellationToken);
        return ToResponse(invitation, managerUsername);
    }

    public async Task<(ImportInvitationsResponse? Result, string? Error)> ImportAsync(
        Guid hrAdminUserId,
        IFormFile file,
        int? expiresInDays,
        bool checkOnly,
        CancellationToken cancellationToken)
    {
        var validDays = CheckExpiry(expiresInDays);
        if (!Path.GetExtension(file.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase)
            || file.Length > InvitationFile.MaxBytes)
        {
            return (null, "Choose a .csv file of at most 1 MB.");
        }

        using var content = new MemoryStream();
        await file.CopyToAsync(content, cancellationToken);
        var (read, error) = InvitationFile.Read(content.ToArray());
        if (error is not null)
        {
            return (null, error);
        }

        var managers = await repository.FindManagerIdsAsync(
            [.. read.Select(row => row.ManagerUsername).OfType<string>().Distinct()], cancellationToken);
        var rows = read
            .Select(row => row.Error is null && row.ManagerUsername is { } username && !managers.ContainsKey(username)
                ? row with { Error = ManagerNotFound }
                : row)
            .ToList();
        if (checkOnly || rows.Any(row => row.Error is not null))
        {
            return (new ImportInvitationsResponse(rows, []), null);
        }

        var now = DateTime.UtcNow;
        var created = rows
            .Select((row, index) => ToResponse(
                AddInvitation(
                    hrAdminUserId,
                    Enum.Parse<UserRole>(row.Role),
                    row.ManagerUsername is { } username ? managers[username] : null,
                    row.Name,
                    // The list is newest first, and should show the file from top to bottom
                    now.AddMilliseconds(-index),
                    validDays),
                row.ManagerUsername))
            .ToList();
        await repository.SaveChangesAsync(cancellationToken);
        return (new ImportInvitationsResponse(rows, created), null);
    }

    private static int CheckExpiry(int? expiresInDays)
    {
        return (expiresInDays ?? 7) is var days and >= 1 and <= 90
            ? days
            : throw new BadHttpRequestException("ExpiresInDays must be between 1 and 90.");
    }

    private Invitation AddInvitation(
        Guid hrAdminUserId,
        UserRole role,
        Guid? managerId,
        string? name,
        DateTime now,
        int expiresInDays)
    {
        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            Code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            Role = role,
            ManagerId = managerId,
            Name = name,
            CreatedByUserId = hrAdminUserId,
            CreatedAt = now,
            ExpiresAt = now.AddDays(expiresInDays)
        };
        repository.AddInvitation(invitation);
        return invitation;
    }

    private static InvitationResponse ToResponse(Invitation invitation, string? managerUsername)
    {
        return new InvitationResponse(
            invitation.Id,
            invitation.Code,
            invitation.Role.ToString(),
            managerUsername,
            invitation.CreatedAt,
            invitation.ExpiresAt,
            invitation.UsedAt,
            invitation.Name);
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
            .Select(i => ToResponse(i, i.ManagerId is { } managerId ? usernames.GetValueOrDefault(managerId) : null))
            .ToList();

        return new Page<InvitationResponse>(items, result.NextCursor);
    }

    public Task<bool> DeleteAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        return repository.DeleteUnusedInvitationAsync(invitationId, cancellationToken);
    }

    /// <summary>For the registration form. Returns null for a code that does not work.</summary>
    public async Task<InvitationCheckResponse?> CheckInvitationAsync(string? registerKey, CancellationToken cancellationToken)
    {
        var invitation = string.IsNullOrWhiteSpace(registerKey)
            ? null
            : await repository.FindInvitationByCodeAsync(registerKey.Trim(), cancellationToken);
        return invitation is null || invitation.UsedAt is not null || invitation.ExpiresAt <= DateTime.UtcNow
            ? null
            : new InvitationCheckResponse(
                invitation.Role.ToString(),
                invitation.Name,
                invitation.ManagerId is not null,
                await departments.ListNamesAsync(cancellationToken));
    }

    public async Task<AuthResult> RegisterAsync(
        RegisterRequest request,
        ClientInfo client,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RegisterKey))
        {
            throw new BadHttpRequestException("Invitation code is required.");
        }

        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || !Enum.IsDefined(role))
        {
            throw new BadHttpRequestException(InvalidRole);
        }

        if (PasswordRules.Check(request.Password, request.Username) is { } weak)
        {
            throw new BadHttpRequestException(weak);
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

        // HR admins have no profile, and so no department
        var department = request.Department;
        if (role != UserRole.HRAdmin)
        {
            department = await departments.ResolveAsync(request.Department, cancellationToken)
                         ?? throw new BadHttpRequestException("There is no such department.");
        }

        // The manager of an old invitation may be deactivated or an employee by now: HR assigns another one later
        var managerId = invitation.ManagerId is not { } invitedBy
            ? await ResolveManagerIdAsync(request, role, cancellationToken)
            : await repository.IsActiveManagerAsync(invitedBy, cancellationToken) ? invitedBy : null;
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
                user.Id, role, request.FirstName, request.LastName, department, managerId, now);
            foreach (var handler in newUserHandlers)
            {
                await handler.HandleAsync(newUser, token);
            }

            var result = IssueTokens(user, client);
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
        ClientInfo client,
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
                : PasswordRules.Check(request.NewPassword, user.Username);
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
        var tokens = IssueTokens(user, client);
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
                IpAddress = client.IpAddress,
                CreatedAt = now
            });
        }
    }

    /// <summary>
    /// For who proved to have the company account. The provider asks for a second step when the company wants one, and a
    /// lockout is about guessing passwords, so neither matters here.
    /// </summary>
    public async Task<(AuthResult? Tokens, string? Problem)> SignInWithCompanyAccountAsync(
        CompanyIdentity identity,
        ClientInfo client,
        CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByCompanyAccountAsync(identity.Issuer, identity.Subject, cancellationToken);
        var problem = user switch
        {
            null => CompanySignInService.NotLinked,
            { IsActive: false } => CompanySignInService.Deactivated,
            _ => null
        };
        var username = user?.Username ?? identity.Email ?? "unknown";
        repository.AddLoginAttempt(new LoginAttempt
        {
            Id = Guid.NewGuid(),
            Username = username.Length > 100 ? username[..100] : username,
            UserId = user?.Id,
            Succeeded = problem is null,
            FailureReason = problem switch
            {
                null => null,
                CompanySignInService.Deactivated => "AccountDeactivated",
                _ => "CompanyAccountNotLinked"
            },
            IpAddress = client.IpAddress,
            CreatedAt = DateTime.UtcNow
        });
        var tokens = problem is null ? IssueTokens(user!, client) : null;
        await repository.SaveChangesAsync(cancellationToken);
        return (tokens, problem);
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
    public Task<AuthResult?> RefreshAsync(string rawRefreshToken, ClientInfo client, CancellationToken cancellationToken)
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
                    IpAddress = client.IpAddress,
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
            var result = IssueTokens(user, client, token);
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

    public async Task<IReadOnlyList<SessionResponse>> ListSessionsAsync(
        Guid userId,
        Guid? currentSessionId,
        CancellationToken cancellationToken)
    {
        return
        [
            .. (await repository.ListSessionsAsync(userId, DateTime.UtcNow, cancellationToken))
                .Select(token => new SessionResponse(
                    token.FamilyId,
                    token.UserAgent,
                    token.IpAddress,
                    token.SessionStartedAt,
                    token.CreatedAt,
                    token.FamilyId == currentSessionId))
        ];
    }

    public Task<bool> EndSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        return transactions.RunAsync(
            token => repository.EndSessionAsync(userId, sessionId, token), cancellationToken);
    }

    public async Task<string?> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
        {
            return "Current password is incorrect.";
        }

        if (PasswordRules.Check(request.NewPassword, user.Username) is { } weak)
        {
            return weak;
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
        await repository.SaveChangesAsync(cancellationToken);
        // Who knew the old password may have connected their own account
        await repository.DeleteCompanyAccountAsync(userId, cancellationToken);
        await repository.DeletePasswordResetAsync(userId, cancellationToken);
        await repository.RevokeAllRefreshTokensForUserAsync(userId, cancellationToken);
        return null;
    }

    public async Task<(bool Found, string? Error)> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return (false, null);
        }

        if (PasswordRules.Check(newPassword, user.Username) is { } weak)
        {
            return (true, weak);
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await repository.SaveChangesAsync(cancellationToken);
        // Who knew the old password may have connected their own account
        await repository.DeleteCompanyAccountAsync(userId, cancellationToken);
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
            replacement = await FindOtherManagerAsync(request.ReplacementManagerUsername, targetUserId, cancellationToken);
            if (replacement is null)
            {
                return (true, ManagerNotFound);
            }
        }

        return await SetActiveAsync(
            actorUserId, targetUserId, request.IsActive, replacement, lastDayIsOver: false, cancellationToken);
    }

    public async Task CloseAccountAsync(
        Guid actorUserId,
        Guid targetUserId,
        Guid? replacementManagerId,
        CancellationToken cancellationToken)
    {
        // Who was chosen to take over the team may be gone by now
        var replacement = replacementManagerId is { } id
                          && await repository.FindUserByIdAsync(id, cancellationToken)
                              is { Role: UserRole.Manager, IsActive: true } manager
            ? manager
            : null;
        var (_, error) = await SetActiveAsync(
            actorUserId, targetUserId, isActive: false, replacement, lastDayIsOver: true, cancellationToken);
        if (error is not null)
        {
            throw new InvalidOperationException($"The account of user {targetUserId} could not be closed: {error}");
        }
    }

    private async Task<User?> FindOtherManagerAsync(string username, Guid exceptUserId, CancellationToken cancellationToken)
    {
        return await repository.FindManagerByUsernameAsync(username.Trim(), cancellationToken) is { } manager
               && manager.Id != exceptUserId
            ? manager
            : null;
    }

    private async Task<(bool Found, string? Error)> SetActiveAsync(
        Guid actorUserId,
        Guid targetUserId,
        bool isActive,
        User? replacement,
        bool lastDayIsOver,
        CancellationToken cancellationToken)
    {
        return await transactions.RunAsync<(bool, string?)>(async token =>
        {
            // Two HR admins may deactivate each other at the same moment. One of them waits here, and is refused
            var hrAdmins = isActive ? [] : await repository.LockActiveHrAdminsAsync(token);
            var user = await repository.LockUserAsync(targetUserId, token);
            if (user is null)
            {
                return (false, null);
            }

            if (user.IsActive == isActive)
            {
                return (true, null);
            }

            if (!isActive && user.Role == UserRole.HRAdmin && hrAdmins.All(admin => admin.Id == user.Id))
            {
                return (true, "The last HR admin cannot be deactivated.");
            }

            var now = DateTime.UtcNow;
            var change = new UserStatusChange(
                actorUserId, user.Id, user.Username, user.Role, isActive, replacement?.Id, replacement?.Username, now, lastDayIsOver);
            foreach (var handler in userStatusHandlers)
            {
                if (await handler.HandleAsync(change, token) is { } refused)
                {
                    return (true, refused);
                }
            }

            user.IsActive = isActive;
            user.DeactivatedAt = isActive ? null : now;
            await repository.SaveChangesAsync(token);

            if (!isActive)
            {
                await repository.RevokeAllRefreshTokensForUserAsync(targetUserId, token);
            }

            return (true, null);
        }, cancellationToken);
    }

    /// <summary>The user stays signed in: tokens with the old role are refused, and the next refresh brings the new one.</summary>
    public async Task<(bool Found, string? Error)> ChangeRoleAsync(
        Guid actorUserId,
        Guid targetUserId,
        ChangeUserRoleRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role)
            || role is not (UserRole.Manager or UserRole.Employee))
        {
            return (true, "Role must be Manager or Employee.");
        }

        User? manager = null;
        User? replacement = null;
        if (role == UserRole.Employee)
        {
            if (!string.IsNullOrWhiteSpace(request.ManagerUsername))
            {
                manager = await FindOtherManagerAsync(request.ManagerUsername, targetUserId, cancellationToken);
                if (manager is null)
                {
                    return (true, ManagerNotFound);
                }
            }

            if (!string.IsNullOrWhiteSpace(request.ReplacementManagerUsername))
            {
                replacement = await FindOtherManagerAsync(
                    request.ReplacementManagerUsername, targetUserId, cancellationToken);
                if (replacement is null)
                {
                    return (true, ManagerNotFound);
                }
            }
        }

        return await transactions.RunAsync<(bool, string?)>(async token =>
        {
            var user = await repository.LockUserAsync(targetUserId, token);
            if (user is null)
            {
                return (false, null);
            }

            if (user.Role == UserRole.HRAdmin)
            {
                return (true, "The role of an HR admin cannot be changed.");
            }

            if (!user.IsActive)
            {
                return (true, "This account is deactivated.");
            }

            if (user.Role == role)
            {
                return (true, null);
            }

            var change = new UserRoleChange(
                actorUserId, user.Id, user.Username, role, manager?.Id, replacement?.Id, replacement?.Username, DateTime.UtcNow);
            foreach (var handler in userRoleHandlers)
            {
                if (await handler.HandleAsync(change, token) is { } refused)
                {
                    return (true, refused);
                }
            }

            user.Role = role;
            await repository.SaveChangesAsync(token);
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
    /// <param name="client">The device.</param>
    /// <param name="previous">The token they replace, whose session goes on, or null for a new session.</param>
    private AuthResult IssueTokens(User user, ClientInfo client, RefreshToken? previous = null)
    {
        var id = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var familyId = previous?.FamilyId ?? id;
        var accessToken = tokenService.CreateAccessToken(user, familyId);
        var rawRefreshToken = tokenService.CreateRefreshToken();
        var refreshTokenExpiresAt = now.AddDays(GetRefreshTokenExpiryDays());

        repository.AddRefreshToken(new RefreshToken
        {
            Id = id,
            UserId = user.Id,
            FamilyId = familyId,
            TokenHash = TokenService.HashRefreshToken(rawRefreshToken),
            ExpiresAt = refreshTokenExpiresAt,
            IsRevoked = false,
            CreatedAt = now,
            SessionStartedAt = previous?.SessionStartedAt ?? now,
            IpAddress = client.IpAddress,
            UserAgent = client.UserAgent
        });

        return new AuthResult(accessToken, rawRefreshToken, refreshTokenExpiresAt);
    }

    private int GetRefreshTokenExpiryDays()
    {
        return int.TryParse(configuration["REFRESH_TOKEN_EXPIRY_DAYS"], out var days) ? days : 7;
    }
}
