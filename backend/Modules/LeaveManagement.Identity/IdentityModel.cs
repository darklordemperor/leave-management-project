using LeaveManagement.Identity.Contracts;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Identity;

internal sealed class IdentityModel : IModuleModel
{
    public static readonly Guid SeedHrAdminId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public string Schema => "identity";

    public void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasIndex(user => user.Username).IsUnique();
            entity.Property(user => user.Username).HasMaxLength(100);
            entity.Property(user => user.PasswordHash).HasMaxLength(255);
            entity.Property(user => user.RegisterKey).HasMaxLength(128);

            entity.HasData(new User
            {
                Id = SeedHrAdminId,
                Username = "hradmin",
                PasswordHash = "$2a$12$gUTSLqMN6DIOnzTynlO7Fux9vciQwMqNdixk4Oz9n5GiFQkqpl.mu",
                Role = UserRole.HRAdmin,
                RegisterKey = null,
                CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.Property(token => token.TokenHash).HasMaxLength(255);
            entity.Property(token => token.IsRevoked).HasDefaultValue(false);

            entity.HasOne(token => token.User)
                .WithMany(user => user.RefreshTokens)
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

internal static class IdentityTables
{
    extension(AppDbContext db)
    {
        public DbSet<User> Users => db.Set<User>();
        public DbSet<RefreshToken> RefreshTokens => db.Set<RefreshToken>();
    }
}
