using System.Security.Cryptography;
using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Data;

namespace LeaveManagement.Identity;

/// <summary>Lets users who forgot their password choose a new one with a link from an email.</summary>
internal sealed class PasswordResetService(
    IAuthRepository repository,
    IPasswordResetSender sender,
    ITransactionRunner transactions,
    ILogger<PasswordResetService> logger)
{
    public const string InvalidToken = "The link is invalid or expired.";
    public static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(30);

    /// <summary>So nobody can fill the mailbox of somebody else.</summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromMinutes(2);

    /// <summary>Does nothing for unknown and deactivated users, which only the log knows.</summary>
    public async Task SendLinkAsync(string username, CancellationToken cancellationToken)
    {
        var user = await repository.FindUserByUsernameAsync(username, cancellationToken);
        if (user is not { IsActive: true })
        {
            logger.LogInformation("Password reset for an unknown or deactivated user.");
            return;
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = DateTime.UtcNow;
        var saved = await repository.TrySavePasswordResetAsync(
            new PasswordResetToken
            {
                UserId = user.Id,
                TokenHash = TokenService.HashRefreshToken(token),
                CreatedAt = now,
                ExpiresAt = now + ValidFor
            },
            now - MinInterval,
            cancellationToken);
        if (!saved)
        {
            logger.LogInformation("Password reset for user {UserId} was asked for again too soon.", user.Id);
            return;
        }

        if (!await sender.SendAsync(user.Id, token, ValidFor, cancellationToken))
        {
            logger.LogWarning("The password reset link of user {UserId} could not be sent.", user.Id);
        }
    }

    /// <summary>Returns why it did not work, or null. Also ends a lockout and all sessions of the user.</summary>
    public Task<string?> ResetAsync(string token, string newPassword, CancellationToken cancellationToken)
    {
        // Without the username: using the link to find it would end the link
        if (PasswordRules.Check(newPassword) is { } weak)
        {
            return Task.FromResult<string?>(weak);
        }

        return transactions.RunAsync<string?>(async cancellation =>
        {
            var user = await repository.UsePasswordResetAsync(
                TokenService.HashRefreshToken(token), DateTime.UtcNow, cancellation);
            if (user is not { IsActive: true })
            {
                return InvalidToken;
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            user.FailedLoginAttempts = 0;
            user.LockoutEndUtc = null;
            await repository.SaveChangesAsync(cancellation);
            // Who knew the old password may have connected their own account
            await repository.DeleteCompanyAccountAsync(user.Id, cancellation);
            await repository.RevokeAllRefreshTokensForUserAsync(user.Id, cancellation);
            return null;
        }, cancellationToken);
    }
}
