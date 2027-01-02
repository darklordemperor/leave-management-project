using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Identity;

internal sealed class IdentityModel : IModuleModel
{
    public static readonly Guid SeedHrAdminId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    /// <summary>The hash of the password in the README.</summary>
    public const string SeedPasswordHash = "$2a$12$gUTSLqMN6DIOnzTynlO7Fux9vciQwMqNdixk4Oz9n5GiFQkqpl.mu";

    public string Schema => "identity";

    public void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasIndex(user => user.Username).IsUnique();
            entity.HasIndex(user => new { user.CreatedAt, user.Id }).IsDescending(true, true);
            entity.Property(user => user.Username).HasMaxLength(User.MaxUsernameLength);
            entity.Property(user => user.PasswordHash).HasMaxLength(255);
            entity.Property(user => user.RegisterKey).HasMaxLength(128);
            entity.Property(user => user.IsActive).HasDefaultValue(true);
            entity.Property(user => user.TwoFactorSecret).HasMaxLength(128);

            entity.HasData(new User
            {
                Id = SeedHrAdminId,
                Username = "hradmin",
                PasswordHash = SeedPasswordHash,
                Role = UserRole.HRAdmin,
                RegisterKey = null,
                IsActive = true,
                CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => token.FamilyId);
            entity.HasIndex(token => token.ExpiresAt);
            entity.Property(token => token.TokenHash).HasMaxLength(255);
            entity.Property(token => token.IsRevoked).HasDefaultValue(false);
            entity.Property(token => token.IpAddress).HasMaxLength(64);
            entity.Property(token => token.UserAgent).HasMaxLength(ClientInfo.MaxUserAgentLength);

            entity.HasOne(token => token.User)
                .WithMany(user => user.RefreshTokens)
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.ToTable("PasswordResetTokens");
            entity.HasKey(token => token.UserId);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.Property(token => token.TokenHash).HasMaxLength(64);
            entity.HasOne<User>()
                .WithOne()
                .HasForeignKey<PasswordResetToken>(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetRequest>(entity =>
        {
            entity.ToTable("PasswordResetRequests");
            entity.Property(request => request.Username).HasMaxLength(User.MaxUsernameLength);
        });

        modelBuilder.Entity<ApiKey>(entity =>
        {
            entity.ToTable("ApiKeys");
            entity.HasIndex(key => key.KeyHash).IsUnique();
            entity.Property(key => key.Name).HasMaxLength(ApiKey.MaxNameLength);
            entity.Property(key => key.KeyHash).HasMaxLength(64);
            entity.Property(key => key.Start).HasMaxLength(20);
        });

        modelBuilder.Entity<RecoveryCode>(entity =>
        {
            entity.ToTable("RecoveryCodes");
            entity.HasKey(code => new { code.UserId, code.CodeHash });
            entity.Property(code => code.CodeHash).HasMaxLength(64);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(code => code.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CompanyAccount>(entity =>
        {
            entity.ToTable("CompanyAccounts");
            entity.HasKey(account => account.UserId);
            entity.HasIndex(account => new { account.Issuer, account.Subject }).IsUnique();
            entity.Property(account => account.Issuer).HasMaxLength(255);
            entity.Property(account => account.Subject).HasMaxLength(255);
            entity.Property(account => account.Email).HasMaxLength(254);
            entity.HasOne<User>()
                .WithOne()
                .HasForeignKey<CompanyAccount>(account => account.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Invitation>(entity =>
        {
            entity.ToTable("Invitations");
            entity.HasIndex(invitation => invitation.Code).IsUnique();
            entity.HasIndex(invitation => new { invitation.CreatedAt, invitation.Id })
                .IsDescending(true, true);
            entity.Property(invitation => invitation.Code).HasMaxLength(64);
            entity.Property(invitation => invitation.Name).HasMaxLength(InvitationFile.MaxNameLength);
        });

        modelBuilder.Entity<LoginAttempt>(entity =>
        {
            entity.ToTable("LoginAttempts");
            entity.HasIndex(a => new { a.CreatedAt, a.Id }).IsDescending(true, true);
            entity.Property(a => a.Username).HasMaxLength(100);
            entity.Property(a => a.FailureReason).HasMaxLength(100);
            entity.Property(a => a.IpAddress).HasMaxLength(64);
        });
    }
}

internal static class IdentityTables
{
    extension(AppDbContext db)
    {
        public DbSet<User> Users => db.Set<User>();
        public DbSet<RefreshToken> RefreshTokens => db.Set<RefreshToken>();
        public DbSet<PasswordResetToken> PasswordResetTokens => db.Set<PasswordResetToken>();
        public DbSet<PasswordResetRequest> PasswordResetRequests => db.Set<PasswordResetRequest>();
        public DbSet<ApiKey> ApiKeys => db.Set<ApiKey>();
        public DbSet<RecoveryCode> RecoveryCodes => db.Set<RecoveryCode>();
        public DbSet<CompanyAccount> CompanyAccounts => db.Set<CompanyAccount>();
        public DbSet<Invitation> Invitations => db.Set<Invitation>();
        public DbSet<LoginAttempt> LoginAttempts => db.Set<LoginAttempt>();
    }
}
