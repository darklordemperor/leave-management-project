using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Api;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LeaveManagement.Identity;

internal sealed class AuthRepository(AppDbContext dbContext) : IAuthRepository
{
    public Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken)
    {
        return dbContext.Users.AnyAsync(user => user.Username == username, cancellationToken);
    }

    public Task<User?> FindUserByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        return dbContext.Users.SingleOrDefaultAsync(user => user.Username == username, cancellationToken);
    }

    public Task<User?> FindUserByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
    }

    public Task<bool> IsSignedInAsync(Guid userId, UserRole role, Guid? sessionId, CancellationToken cancellationToken)
    {
        var tokens = dbContext.RefreshTokens;
        return dbContext.Users.AnyAsync(
            user => user.Id == userId
                    && user.IsActive
                    && user.Role == role
                    && (sessionId == null || tokens.Any(token => token.FamilyId == sessionId && !token.IsRevoked)),
            cancellationToken);
    }

    public Task<bool> IsActiveManagerAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.Users.AnyAsync(
            user => user.Id == userId && user.IsActive && user.Role == UserRole.Manager, cancellationToken);
    }

    public async Task<IReadOnlyList<User>> LockActiveHrAdminsAsync(CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .FromSql($"""
                SELECT * FROM identity."Users" WHERE "Role" = {(int)UserRole.HRAdmin} AND "IsActive" ORDER BY "Id" FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    public async Task<User?> LockUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return (await dbContext.Users
            .FromSql($"""SELECT * FROM identity."Users" WHERE "Id" = {userId} FOR UPDATE""")
            .ToListAsync(cancellationToken)).SingleOrDefault();
    }

    public Task<User?> FindManagerByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        return dbContext.Users.SingleOrDefaultAsync(
            user => user.Username == username && user.Role == UserRole.Manager && user.IsActive,
            cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, Guid>> FindManagerIdsAsync(
        IReadOnlyCollection<string> usernames,
        CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .Where(user => usernames.Contains(user.Username) && user.Role == UserRole.Manager && user.IsActive)
            .ToDictionaryAsync(user => user.Username, user => user.Id, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> FindUsernamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await dbContext.Users
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Username, cancellationToken);
    }

    public async Task<RefreshToken?> LockRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var familyId = await dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => (Guid?)token.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);
        if (familyId is null)
        {
            return null;
        }

        await LockSessionAsync(familyId.Value, cancellationToken);
        return await dbContext.RefreshTokens
            .Include(token => token.User)
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
    }

    /// <summary>Not a lock on rows: a session that is being ended must not get a new token that nobody sees yet.</summary>
    private Task LockSessionAsync(Guid familyId, CancellationToken cancellationToken)
    {
        return dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({familyId.ToString()}, 0))", cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> ListSessionsAsync(
        Guid userId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        return await dbContext.RefreshTokens
            .AsNoTracking()
            .Where(token => token.UserId == userId && !token.IsRevoked && token.ExpiresAt > now)
            .OrderByDescending(token => token.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> EndSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await LockSessionAsync(sessionId, cancellationToken);
        return await dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.FamilyId == sessionId && !token.IsRevoked)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken) > 0;
    }

    public async Task<bool> RevokeRefreshTokenFamilyAsync(Guid familyId, CancellationToken cancellationToken)
    {
        return await dbContext.RefreshTokens
            .Where(token => token.FamilyId == familyId && !token.IsRevoked)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken) > 0;
    }

    public async Task<int> DeleteExpiredTokensAsync(DateTime now, CancellationToken cancellationToken)
    {
        return await dbContext.RefreshTokens.Where(token => token.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken)
            + await dbContext.PasswordResetTokens.Where(token => token.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> DeleteLoginAttemptsBeforeAsync(DateTime time, CancellationToken cancellationToken)
    {
        return dbContext.LoginAttempts.Where(attempt => attempt.CreatedAt < time).ExecuteDeleteAsync(cancellationToken);
    }

    public Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken)
    {
        return dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken);
    }

    public Task RevokeAllRefreshTokensForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.RefreshTokens
            .Where(token => token.UserId == userId && !token.IsRevoked)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken);
    }

    public async Task<bool> TrySavePasswordResetAsync(
        PasswordResetToken token,
        DateTime notAfter,
        CancellationToken cancellationToken)
    {
        return await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO identity."PasswordResetTokens" AS current ("UserId", "TokenHash", "CreatedAt", "ExpiresAt")
            VALUES ({token.UserId}, {token.TokenHash}, {token.CreatedAt}, {token.ExpiresAt})
            ON CONFLICT ("UserId") DO UPDATE
            SET "TokenHash" = EXCLUDED."TokenHash", "CreatedAt" = EXCLUDED."CreatedAt", "ExpiresAt" = EXCLUDED."ExpiresAt"
            WHERE current."CreatedAt" <= {notAfter}
            """, cancellationToken) == 1;
    }

    public async Task<User?> UsePasswordResetAsync(string tokenHash, DateTime now, CancellationToken cancellationToken)
    {
        var valid = dbContext.PasswordResetTokens.Where(token => token.TokenHash == tokenHash && token.ExpiresAt > now);
        var userId = await valid.Select(token => (Guid?)token.UserId).SingleOrDefaultAsync(cancellationToken);

        return userId is null || await valid.ExecuteDeleteAsync(cancellationToken) == 0
            ? null
            : await dbContext.Users.SingleAsync(user => user.Id == userId, cancellationToken);
    }

    public Task AddPasswordResetRequestAsync(
        PasswordResetRequest request,
        int maxWaiting,
        CancellationToken cancellationToken)
    {
        return dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO identity."PasswordResetRequests" ("Id", "Username", "CreatedAt")
            SELECT {request.Id}, {request.Username}, {request.CreatedAt}
            WHERE (SELECT count(*) FROM identity."PasswordResetRequests") < {maxWaiting}
            """, cancellationToken);
    }

    public async Task<PasswordResetRequest?> TakePasswordResetRequestAsync(CancellationToken cancellationToken)
    {
        // The ids are in the order of the time
        return (await dbContext.PasswordResetRequests
            .FromSql($"""
                DELETE FROM identity."PasswordResetRequests"
                WHERE "Id" = (
                    SELECT "Id" FROM identity."PasswordResetRequests" ORDER BY "Id" LIMIT 1 FOR UPDATE SKIP LOCKED)
                RETURNING *
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken)).SingleOrDefault();
    }

    public Task DeletePasswordResetAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.PasswordResetTokens
            .Where(token => token.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public Task<int> CountRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.RecoveryCodes.CountAsync(code => code.UserId == userId, cancellationToken);
    }

    public async Task<bool> TryEnableTwoFactorAsync(
        Guid userId,
        string encryptedSecret,
        long step,
        DateTime now,
        CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .Where(user => user.Id == userId && user.TwoFactorEnabledAt == null && user.TwoFactorSecret == encryptedSecret)
            .ExecuteUpdateAsync(set => set
                .SetProperty(user => user.TwoFactorEnabledAt, now)
                .SetProperty(user => user.TwoFactorLastStep, step), cancellationToken) == 1;
    }

    public async Task ReplaceRecoveryCodesAsync(
        Guid userId,
        IReadOnlyCollection<string> hashes,
        CancellationToken cancellationToken)
    {
        await dbContext.RecoveryCodes.Where(code => code.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        var codes = hashes.ToArray();
        await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO identity."RecoveryCodes" ("UserId", "CodeHash") SELECT {userId}, unnest({codes})
            """, cancellationToken);
    }

    public async Task<bool> TryUseTwoFactorStepAsync(Guid userId, long step, CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .Where(user => user.Id == userId && (user.TwoFactorLastStep == null || user.TwoFactorLastStep < step))
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.TwoFactorLastStep, step), cancellationToken) == 1;
    }

    public async Task<bool> TryUseRecoveryCodeAsync(Guid userId, string codeHash, CancellationToken cancellationToken)
    {
        return await dbContext.RecoveryCodes
            .Where(code => code.UserId == userId && code.CodeHash == codeHash)
            .ExecuteDeleteAsync(cancellationToken) == 1;
    }

    public async Task<bool> RemoveTwoFactorAsync(Guid userId, CancellationToken cancellationToken)
    {
        await dbContext.RecoveryCodes.Where(code => code.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        return await dbContext.Users
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(user => user.TwoFactorSecret, (string?)null)
                .SetProperty(user => user.TwoFactorEnabledAt, (DateTime?)null)
                .SetProperty(user => user.TwoFactorLastStep, (long?)null), cancellationToken) == 1;
    }

    public void AddUser(User user)
    {
        dbContext.Users.Add(user);
    }

    public void AddRefreshToken(RefreshToken refreshToken)
    {
        dbContext.RefreshTokens.Add(refreshToken);
    }

    public void AddInvitation(Invitation invitation)
    {
        dbContext.Invitations.Add(invitation);
    }

    public void AddLoginAttempt(LoginAttempt attempt)
    {
        dbContext.LoginAttempts.Add(attempt);
    }

    public async Task<Page<LoginAttempt>> ListLoginAttemptsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = dbContext.LoginAttempts.AsNoTracking();
        if (page.After is { } after)
        {
            query = query.Where(a => EF.Functions.LessThan(
                ValueTuple.Create(a.CreatedAt, a.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);

        return Page<LoginAttempt>.From(rows, page.Limit, a => new PageCursor(a.CreatedAt, a.Id));
    }

    public Task<Invitation?> FindInvitationByCodeAsync(string code, CancellationToken cancellationToken)
    {
        return dbContext.Invitations
            .AsNoTracking()
            .SingleOrDefaultAsync(invitation => invitation.Code == code, cancellationToken);
    }

    public async Task<bool> TryConsumeInvitationAsync(Guid invitationId, Guid usedByUserId, DateTime now, CancellationToken cancellationToken)
    {
        var updated = await dbContext.Invitations
            .Where(invitation => invitation.Id == invitationId && invitation.UsedAt == null && invitation.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set
                .SetProperty(invitation => invitation.UsedAt, now)
                .SetProperty(invitation => invitation.UsedByUserId, usedByUserId),
                cancellationToken);

        return updated == 1;
    }

    public async Task<Page<Invitation>> ListInvitationsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = dbContext.Invitations.AsNoTracking();

        if (page.After is { } after)
        {
            query = query.Where(i => EF.Functions.LessThan(
                ValueTuple.Create(i.CreatedAt, i.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        var rows = await query
            .OrderByDescending(i => i.CreatedAt)
            .ThenByDescending(i => i.Id)
            .Take(page.Limit + 1)
            .ToListAsync(cancellationToken);

        return Page<Invitation>.From(rows, page.Limit, i => new PageCursor(i.CreatedAt, i.Id));
    }

    public async Task<bool> DeleteUnusedInvitationAsync(Guid invitationId, CancellationToken cancellationToken)
    {
        var deleted = await dbContext.Invitations
            .Where(invitation => invitation.Id == invitationId && invitation.UsedAt == null)
            .ExecuteDeleteAsync(cancellationToken);

        return deleted == 1;
    }

    public Task<CompanyAccount?> FindCompanyAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        return dbContext.CompanyAccounts.AsNoTracking()
            .SingleOrDefaultAsync(account => account.UserId == userId, cancellationToken);
    }

    public Task<User?> FindUserByCompanyAccountAsync(string issuer, string subject, CancellationToken cancellationToken)
    {
        var accounts = dbContext.CompanyAccounts
            .Where(account => account.Issuer == issuer && account.Subject == subject);
        return dbContext.Users.SingleOrDefaultAsync(
            user => accounts.Any(account => account.UserId == user.Id), cancellationToken);
    }

    public async Task<bool> TrySaveCompanyAccountAsync(CompanyAccount account, CancellationToken cancellationToken)
    {
        var known = await dbContext.CompanyAccounts
            .SingleOrDefaultAsync(known => known.UserId == account.UserId, cancellationToken);
        if (known is null)
        {
            dbContext.CompanyAccounts.Add(account);
        }
        else
        {
            dbContext.Entry(known).CurrentValues.SetValues(account);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                                           {
                                               SqlState: PostgresErrorCodes.UniqueViolation
                                           })
        {
            return false;
        }
    }

    public async Task<bool> DeleteCompanyAccountAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await dbContext.CompanyAccounts
            .Where(account => account.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken) > 0;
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
