using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Leave;

internal sealed class LeaveModel : IModuleModel
{
    public string Schema => "leave";

    public void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<EmployeeProfile>(entity =>
        {
            entity.ToTable("EmployeeProfiles", table => table.HasCheckConstraint(
                "CK_EmployeeProfiles_LeaveBalances",
                """
                "AnnualLeaveBalance" >= 0 AND "SickLeaveBalance" >= 0
                """));
            entity.HasIndex(profile => profile.UserId).IsUnique();
            entity.HasIndex(profile => profile.ManagerId);
            entity.Property(profile => profile.FirstName).HasMaxLength(100);
            entity.Property(profile => profile.LastName).HasMaxLength(100);
            entity.Property(profile => profile.Department).HasMaxLength(100);
            entity.Property(profile => profile.AnnualLeaveBalance).HasDefaultValue(10);
            entity.Property(profile => profile.SickLeaveBalance).HasDefaultValue(5);
        });

        modelBuilder.Entity<ManagerProfile>(entity =>
        {
            entity.ToTable("ManagerProfiles", table => table.HasCheckConstraint(
                "CK_ManagerProfiles_MaxAwayPerDay",
                """
                "MaxAwayPerDay" > 0
                """));
            entity.HasIndex(profile => profile.UserId).IsUnique();
            entity.Property(profile => profile.FirstName).HasMaxLength(100);
            entity.Property(profile => profile.LastName).HasMaxLength(100);
            entity.Property(profile => profile.Department).HasMaxLength(100);
        });

        modelBuilder.Entity<LeaveRequest>(entity =>
        {
            entity.ToTable("LeaveRequests");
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
            // Who is away: read while the team is locked, so it has to be quick. Leaves out the years before
            entity.HasIndex(request => new { request.EmployeeId, request.EndDate })
                .HasFilter($"""
                    "Status" IN ({(int)LeaveRequestStatus.Pending}, {(int)LeaveRequestStatus.Approved})
                    """);
            entity.Property(request => request.IdempotencyKey).HasMaxLength(128);
            entity.Property(request => request.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.RejectionReason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.Version).IsRowVersion();
        });

        modelBuilder.Entity<ActivityLog>(entity =>
        {
            entity.ToTable("ActivityLogs");
            entity.HasIndex(log => new { log.CreatedAt, log.Id }).IsDescending();
            // A whole rejection reason and the sentence around it
            entity.Property(log => log.Message).HasMaxLength(LeaveRequest.MaxReasonLength + 200);

            entity.HasOne(log => log.LeaveRequest)
                .WithMany(request => request.ActivityLogs)
                .HasForeignKey(log => log.LeaveRequestId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }
}

internal static class LeaveTables
{
    extension(AppDbContext db)
    {
        public DbSet<EmployeeProfile> EmployeeProfiles => db.Set<EmployeeProfile>();
        public DbSet<ManagerProfile> ManagerProfiles => db.Set<ManagerProfile>();
        public DbSet<LeaveRequest> LeaveRequests => db.Set<LeaveRequest>();
        public DbSet<ActivityLog> ActivityLogs => db.Set<ActivityLog>();
    }
}
