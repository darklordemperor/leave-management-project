using System.Text.Json;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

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
            entity.Property(profile => profile.AnnualLeaveBalance).HasPrecision(5, 1).HasDefaultValue(10m);
            entity.Property(profile => profile.SickLeaveBalance).HasPrecision(5, 1).HasDefaultValue(5m);
            entity.Property(profile => profile.OtherLeaveBalances)
                .HasColumnType("jsonb")
                .HasDefaultValueSql("'{}'")
                .HasConversion(
                    balances => JsonSerializer.Serialize(balances, JsonSerializerOptions.Default),
                    json => JsonSerializer.Deserialize<Dictionary<string, decimal>>(json, JsonSerializerOptions.Default)!,
                    // Without it EF would not see a changed balance inside the dictionary
                    new ValueComparer<Dictionary<string, decimal>>(
                        (one, other) => one!.Count == other!.Count && !one.Except(other).Any(),
                        balances => balances.Aggregate(0, (hash, balance) => hash ^ balance.GetHashCode()),
                        balances => new Dictionary<string, decimal>(balances)));
        });

        modelBuilder.Entity<LeaveTypeDefinition>(entity =>
        {
            entity.ToTable("LeaveTypes");
            entity.HasKey(type => type.Name);
            entity.Property(type => type.Name).HasMaxLength(LeaveTypeDefinition.MaxNameLength);
            entity.Property(type => type.ThaiName).HasMaxLength(LeaveTypeDefinition.MaxThaiNameLength);
            entity.Property(type => type.DefaultDays).HasPrecision(5, 1);
            entity.Property(type => type.AttachmentThresholdDays).HasPrecision(5, 1);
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
            // Approved leave of a team that waits to be cancelled, which is rare
            entity.HasIndex(request => new { request.EmployeeId, request.CancellationRequestedAt })
                .HasFilter($"""
                    "Status" = {(int)LeaveRequestStatus.Approved} AND "CancellationRequestedAt" IS NOT NULL
                    """);
            entity.Property(request => request.LeaveType).HasMaxLength(LeaveTypeDefinition.MaxNameLength);
            entity.Property(request => request.CancellationReason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.IdempotencyKey).HasMaxLength(128);
            entity.Property(request => request.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.RejectionReason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.Days).HasPrecision(5, 1);
            entity.Property(request => request.HalfDay).HasDefaultValue(HalfDayPart.Full);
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

        modelBuilder.Entity<PublicHoliday>(entity =>
        {
            entity.ToTable("PublicHolidays");
            entity.HasIndex(holiday => holiday.Date).IsUnique();
            entity.Property(holiday => holiday.Name).HasMaxLength(PublicHoliday.MaxNameLength);
        });

        modelBuilder.Entity<YearlyRollover>(entity =>
        {
            entity.ToTable("YearlyRollovers");
            entity.HasIndex(rollover => rollover.Year).IsUnique();
            entity.Property(rollover => rollover.AnnualEntitlement).HasPrecision(5, 1);
            entity.Property(rollover => rollover.SickEntitlement).HasPrecision(5, 1);
            entity.Property(rollover => rollover.MaxCarryOverDays).HasPrecision(5, 1);
        });

        modelBuilder.Entity<LeaveAttachment>(entity =>
        {
            entity.ToTable("LeaveAttachments");
            entity.HasIndex(a => a.LeaveRequestId);
            entity.Property(a => a.FileName).HasMaxLength(255);
            entity.Property(a => a.ContentType).HasMaxLength(100);
            entity.Property(a => a.StorageKey).HasMaxLength(255);
        });

        modelBuilder.Entity<ManagerDelegation>(entity =>
        {
            entity.ToTable("ManagerDelegations");
            entity.HasIndex(d => new { d.DelegateManagerId, d.StartDate, d.EndDate });
            entity.HasIndex(d => d.ManagerId);
        });

        modelBuilder.Entity<LeavePolicy>(entity =>
        {
            entity.ToTable("LeavePolicies");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.DefaultAnnualDays).HasPrecision(5, 1);
            entity.Property(p => p.DefaultSickDays).HasPrecision(5, 1);
            entity.Property(p => p.SickAttachmentThresholdDays).HasPrecision(5, 1);
            entity.HasData(new LeavePolicy
            {
                Id = LeavePolicy.SingletonId,
                DefaultAnnualDays = 10m,
                DefaultSickDays = 5m,
                AnnualMinNoticeDays = 0,
                SickAttachmentThresholdDays = 0m,
                UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            });
        });

        modelBuilder.Entity<LeaveReminder>(entity =>
        {
            entity.ToTable("LeaveReminders");
            entity.HasIndex(r => new { r.LeaveRequestId, r.ReminderType }).IsUnique();
            entity.Property(r => r.ReminderType).HasMaxLength(32);
        });

        modelBuilder.Entity<CalendarFeedToken>(entity =>
        {
            entity.ToTable("CalendarFeedTokens");
            entity.HasKey(t => t.UserId);
            entity.HasIndex(t => t.Token).IsUnique();
            entity.Property(t => t.Token).HasMaxLength(64);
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
        public DbSet<PublicHoliday> PublicHolidays => db.Set<PublicHoliday>();
        public DbSet<YearlyRollover> YearlyRollovers => db.Set<YearlyRollover>();
        public DbSet<LeaveAttachment> LeaveAttachments => db.Set<LeaveAttachment>();
        public DbSet<ManagerDelegation> ManagerDelegations => db.Set<ManagerDelegation>();
        public DbSet<LeavePolicy> LeavePolicies => db.Set<LeavePolicy>();
        public DbSet<LeaveTypeDefinition> LeaveTypes => db.Set<LeaveTypeDefinition>();
        public DbSet<LeaveReminder> LeaveReminders => db.Set<LeaveReminder>();
        public DbSet<CalendarFeedToken> CalendarFeedTokens => db.Set<CalendarFeedToken>();
    }
}
