using LeaveManagement.API.Domain.Entities;
using LeaveManagement.API.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Data;

public sealed class LeaveManagementDbContext(DbContextOptions<LeaveManagementDbContext> options) : DbContext(options)
{
    public static readonly Guid SeedHrAdminId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public DbSet<User> Users => Set<User>();
    public DbSet<EmployeeProfile> EmployeeProfiles => Set<EmployeeProfile>();
    public DbSet<ManagerProfile> ManagerProfiles => Set<ManagerProfile>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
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

        modelBuilder.Entity<EmployeeProfile>(entity =>
        {
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_EmployeeProfiles_LeaveBalances",
                """
                "AnnualLeaveBalance" >= 0 AND "SickLeaveBalance" >= 0
                """));
            entity.HasIndex(profile => profile.UserId).IsUnique();
            entity.Property(profile => profile.FirstName).HasMaxLength(100);
            entity.Property(profile => profile.LastName).HasMaxLength(100);
            entity.Property(profile => profile.Department).HasMaxLength(100);
            entity.Property(profile => profile.AnnualLeaveBalance).HasDefaultValue(10);
            entity.Property(profile => profile.SickLeaveBalance).HasDefaultValue(5);

            entity.HasOne(profile => profile.User)
                .WithOne(user => user.EmployeeProfile)
                .HasForeignKey<EmployeeProfile>(profile => profile.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(profile => profile.Manager)
                .WithMany(user => user.ManagedEmployees)
                .HasForeignKey(profile => profile.ManagerId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ManagerProfile>(entity =>
        {
            entity.HasIndex(profile => profile.UserId).IsUnique();
            entity.Property(profile => profile.FirstName).HasMaxLength(100);
            entity.Property(profile => profile.LastName).HasMaxLength(100);
            entity.Property(profile => profile.Department).HasMaxLength(100);

            entity.HasOne(profile => profile.User)
                .WithOne(user => user.ManagerProfile)
                .HasForeignKey<ManagerProfile>(profile => profile.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LeaveRequest>(entity =>
        {
            // A cancelled or expired request does not stop the employee from asking for the same days again
            entity.HasIndex(request => request.IdempotencyKey)
                .IsUnique()
                .HasFilter($"""
                    "Status" NOT IN ({(int)LeaveRequestStatus.Cancelled}, {(int)LeaveRequestStatus.Expired})
                    """);
            // Lists of one employee, and of everyone
            entity.HasIndex(request => new { request.EmployeeId, request.CreatedAt, request.Id })
                .IsDescending(false, true, true);
            entity.HasIndex(request => new { request.CreatedAt, request.Id }).IsDescending();
            // Pending requests of a team, and the expiry job. Small, because most requests are decided
            entity.HasIndex(request => new { request.EmployeeId, request.ExpiresAt })
                .HasFilter($"""
                    "Status" = {(int)LeaveRequestStatus.Pending}
                    """);
            entity.Property(request => request.IdempotencyKey).HasMaxLength(128);
            entity.Property(request => request.Reason).HasMaxLength(1000);
            entity.Property(request => request.RejectionReason).HasMaxLength(1000);
            entity.Property(request => request.Version).IsRowVersion();

            entity.HasOne(request => request.Employee)
                .WithMany(user => user.LeaveRequests)
                .HasForeignKey(request => request.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasIndex(notification => new
                {
                    notification.UserId, notification.IsRead, notification.CreatedAt, notification.Id
                })
                .IsDescending(false, false, true, true);
            entity.Property(notification => notification.Message).HasMaxLength(1000);
            entity.Property(notification => notification.IsRead).HasDefaultValue(false);

            entity.HasOne(notification => notification.User)
                .WithMany(user => user.Notifications)
                .HasForeignKey(notification => notification.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(notification => notification.LeaveRequest)
                .WithMany(request => request.Notifications)
                .HasForeignKey(notification => notification.LeaveRequestId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.Property(token => token.TokenHash).HasMaxLength(255);
            entity.Property(token => token.IsRevoked).HasDefaultValue(false);

            entity.HasOne(token => token.User)
                .WithMany(user => user.RefreshTokens)
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ActivityLog>(entity =>
        {
            entity.HasIndex(log => new { log.CreatedAt, log.Id }).IsDescending();
            entity.Property(log => log.Message).HasMaxLength(1000);

            entity.HasOne(log => log.Actor)
                .WithMany(user => user.ActivityLogs)
                .HasForeignKey(log => log.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(log => log.LeaveRequest)
                .WithMany(request => request.ActivityLogs)
                .HasForeignKey(log => log.LeaveRequestId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OutboxEvent>(entity =>
        {
            entity.HasKey(e => e.Sequence);
            entity.Property(e => e.Sequence).UseIdentityAlwaysColumn();
            entity.HasIndex(e => e.EventId).IsUnique();
            entity.Property(e => e.Type).HasMaxLength(50);
            entity.Property(e => e.Key).HasMaxLength(100);
            entity.Property(e => e.Payload).HasColumnType("jsonb");
            entity.Property(e => e.TraceParent).HasMaxLength(100);
            // Nearly always empty, because the publisher is quick
            entity.HasIndex(e => e.Sequence, "IX_OutboxEvents_Unpublished").HasFilter("""
                "PublishedAt" IS NULL
                """);
        });
    }
}
