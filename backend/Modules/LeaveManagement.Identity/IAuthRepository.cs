using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Api;

namespace LeaveManagement.Identity;

internal interface IAuthRepository
{
    Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken);

    Task<User?> FindUserByUsernameAsync(string username, CancellationToken cancellationToken);

    Task<User?> FindUserByIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Whether the user is active, still has the role, and did not end the session.</summary>
    Task<bool> IsSignedInAsync(Guid userId, UserRole role, Guid? sessionId, CancellationToken cancellationToken);

    /// <summary>Whether the user is still a manager who can sign in.</summary>
    Task<bool> IsActiveManagerAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The active HR admins, who stay as they are until the transaction ends.</summary>
    Task<IReadOnlyList<User>> LockActiveHrAdminsAsync(CancellationToken cancellationToken);

    /// <summary>The user, who stays as they are until the transaction ends.</summary>
    Task<User?> LockUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Only an active one, because a deactivated manager gets no employees.</summary>
    Task<User?> FindManagerByUsernameAsync(string username, CancellationToken cancellationToken);

    /// <summary>Ids of the active managers among these usernames.</summary>
    Task<IReadOnlyDictionary<string, Guid>> FindManagerIdsAsync(
        IReadOnlyCollection<string> usernames, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> FindUsernamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// Finds a token with its user, and lets nobody else use or revoke one of the same family until the transaction ends.
    /// </summary>
    Task<RefreshToken?> LockRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>The latest token of every open session of the user, last used first.</summary>
    Task<IReadOnlyList<RefreshToken>> ListSessionsAsync(Guid userId, DateTime now, CancellationToken cancellationToken);

    /// <summary>
    /// Ends a session of the user, also when it is being renewed at this moment. Has to run in a transaction. Returns false
    /// when it was not open.
    /// </summary>
    Task<bool> EndSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Ends a session. Returns whether it was still open.</summary>
    Task<bool> RevokeRefreshTokenFamilyAsync(Guid familyId, CancellationToken cancellationToken);

    Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken);

    Task RevokeAllRefreshTokensForUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the link of the user, or returns false when they got one after <paramref name="notAfter"/>. Of simultaneous
    /// calls only one succeeds.
    /// </summary>
    Task<bool> TrySavePasswordResetAsync(PasswordResetToken token, DateTime notAfter, CancellationToken cancellationToken);

    /// <summary>Deletes a valid link and returns its user, or null. Of simultaneous calls only one succeeds.</summary>
    Task<User?> UsePasswordResetAsync(string tokenHash, DateTime now, CancellationToken cancellationToken);

    /// <summary>Does nothing when more than the limit wait already.</summary>
    Task AddPasswordResetRequestAsync(PasswordResetRequest request, int maxWaiting, CancellationToken cancellationToken);

    /// <summary>Deletes the oldest request and returns it, or null. Another instance does not get the same one.</summary>
    Task<PasswordResetRequest?> TakePasswordResetRequestAsync(CancellationToken cancellationToken);

    Task DeletePasswordResetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Deletes tokens and links that expired before <paramref name="now"/>, and returns how many.</summary>
    Task<int> DeleteExpiredTokensAsync(DateTime now, CancellationToken cancellationToken);

    Task<int> DeleteLoginAttemptsBeforeAsync(DateTime time, CancellationToken cancellationToken);

    Task<int> CountRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Returns false when it is on already, or when another setup replaced the secret.</summary>
    Task<bool> TryEnableTwoFactorAsync(
        Guid userId, string encryptedSecret, long step, DateTime now, CancellationToken cancellationToken);

    Task ReplaceRecoveryCodesAsync(Guid userId, IReadOnlyCollection<string> hashes, CancellationToken cancellationToken);

    /// <summary>Returns false when a code of this step or a later one was used already.</summary>
    Task<bool> TryUseTwoFactorStepAsync(Guid userId, long step, CancellationToken cancellationToken);

    Task<bool> TryUseRecoveryCodeAsync(Guid userId, string codeHash, CancellationToken cancellationToken);

    /// <summary>Returns false when there is no such user.</summary>
    Task<bool> RemoveTwoFactorAsync(Guid userId, CancellationToken cancellationToken);

    Task<CompanyAccount?> FindCompanyAccountAsync(Guid userId, CancellationToken cancellationToken);

    Task<User?> FindUserByCompanyAccountAsync(string issuer, string subject, CancellationToken cancellationToken);

    /// <summary>Replaces the one of the user. Returns false when it belongs to another user.</summary>
    Task<bool> TrySaveCompanyAccountAsync(CompanyAccount account, CancellationToken cancellationToken);

    /// <summary>Returns false when there was none.</summary>
    Task<bool> DeleteCompanyAccountAsync(Guid userId, CancellationToken cancellationToken);

    void AddUser(User user);

    void AddRefreshToken(RefreshToken refreshToken);

    void AddInvitation(Invitation invitation);

    void AddLoginAttempt(LoginAttempt attempt);

    Task<Page<LoginAttempt>> ListLoginAttemptsAsync(PageRequest page, CancellationToken cancellationToken);

    Task<Invitation?> FindInvitationByCodeAsync(string code, CancellationToken cancellationToken);

    Task<bool> TryConsumeInvitationAsync(Guid invitationId, Guid usedByUserId, DateTime now, CancellationToken cancellationToken);

    Task<Page<Invitation>> ListInvitationsAsync(PageRequest page, CancellationToken cancellationToken);

    Task<bool> DeleteUnusedInvitationAsync(Guid invitationId, CancellationToken cancellationToken);

    /// <summary>Saves, or returns false when someone else registered the username meanwhile.</summary>
    Task<bool> TrySaveNewUserAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
