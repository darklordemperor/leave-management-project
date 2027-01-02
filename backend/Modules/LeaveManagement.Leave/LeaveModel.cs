using System.Text.Json;
using LeaveManagement.Leave.Contracts;
using LeaveManagement.Leave.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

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
            // Without the sentinel EF takes 0 for "not set", and somebody new with 0 days would get the default of the column
            entity.Property(profile => profile.AnnualLeaveBalance).HasPrecision(5, 1).HasDefaultValue(10m).HasSentinel(-1m);
            entity.Property(profile => profile.SickLeaveBalance).HasPrecision(5, 1).HasDefaultValue(5m).HasSentinel(-1m);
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
            entity.Property(profile => profile.AnnualEntitlement).HasPrecision(5, 1);
            entity.Property(profile => profile.CarriedOverDaysLeft).HasPrecision(5, 1);
            entity.Property(profile => profile.LeavingDaysTaken).HasPrecision(5, 1);
            entity.Property(profile => profile.LeavingDaysTooMany).HasPrecision(5, 1);
            entity.Property(profile => profile.WorkingDays)
                .HasDefaultValue(WorkWeek.MondayToFriday)
                .HasSentinel(WorkWeek.MondayToFriday);
            // For the job that closes accounts. Small, because few people are leaving
            entity.HasIndex(profile => profile.LastWorkingDay)
                .HasFilter("""
                    "LastWorkingDay" IS NOT NULL AND NOT "IsAccountClosed"
                    """);
            IsJson(entity.Property(profile => profile.LastYear));
            IsJson(entity.Property(profile => profile.CompensatoryDays)).HasDefaultValueSql("'[]'");
            entity.Ignore(profile => profile.ServiceStart);
            // For the job that lets them expire. Small, because few people have some
            entity.HasIndex(profile => profile.CompensatoryExpiresOn)
                .HasFilter("""
                    "CompensatoryExpiresOn" IS NOT NULL
                    """);
            IsJson(entity.Property(profile => profile.TakenAhead)).HasDefaultValueSql("'{}'");
            entity.HasMany(profile => profile.BalanceChanges)
                .WithOne()
                .HasForeignKey(change => change.EmployeeProfileId);
        });

        modelBuilder.Entity<LeaveBalanceChange>(entity =>
        {
            entity.ToTable("LeaveBalanceChanges");
            // Otherwise EF takes a new line with an id for one that exists
            entity.Property(change => change.Id).ValueGeneratedNever();
            entity.HasIndex(change => new { change.EmployeeProfileId, change.CreatedAt, change.Id })
                .IsDescending(false, true, true);
            entity.Property(change => change.LeaveType).HasMaxLength(LeaveTypeDefinition.MaxNameLength);
            entity.Property(change => change.Days).HasPrecision(5, 1);
            entity.Property(change => change.DaysLeft).HasPrecision(5, 1);
        });

        modelBuilder.Entity<LeaveTypeDefinition>(entity =>
        {
            entity.ToTable("LeaveTypes");
            entity.HasKey(type => type.Name);
            entity.Property(type => type.Name).HasMaxLength(LeaveTypeDefinition.MaxNameLength);
            entity.Property(type => type.ThaiName).HasMaxLength(LeaveTypeDefinition.MaxThaiNameLength);
            entity.Property(type => type.DefaultDays).HasPrecision(5, 1);
            entity.Property(type => type.AttachmentThresholdDays).HasPrecision(5, 1);
            entity.Ignore(type => type.Rules);
        });

        modelBuilder.Entity<Department>(entity =>
        {
            entity.ToTable("Departments");
            entity.HasIndex(department => department.NameKey).IsUnique();
            entity.Property(department => department.Name).HasMaxLength(Department.MaxNameLength);
            entity.Property(department => department.NameKey).HasMaxLength(Department.MaxNameLength);
        });

        modelBuilder.Entity<BlockedPeriod>(entity =>
        {
            entity.ToTable("BlockedPeriods");
            entity.HasIndex(period => period.EndDate);
            entity.Property(period => period.Department).HasMaxLength(Department.MaxNameLength);
            entity.Property(period => period.Reason).HasMaxLength(BlockedPeriod.MaxReasonLength);
        });

        modelBuilder.Entity<OvertimeRequest>(entity =>
        {
            entity.ToTable("OvertimeRequests");
            entity.Property(request => request.Id).ValueGeneratedNever();
            entity.HasIndex(request => new { request.EmployeeId, request.CreatedAt, request.Id })
                .IsDescending(false, true, true);
            // What waits for a decision, which is little
            entity.HasIndex(request => new { request.CreatedAt, request.Id })
                .IsDescending()
                .HasFilter($"""
                    "Status" = {(int)OvertimeStatus.Pending}
                    """);
            // One day cannot be paid twice
            entity.HasIndex(request => new { request.EmployeeId, request.WorkedOn })
                .IsUnique()
                .HasFilter($"""
                    "Status" IN ({(int)OvertimeStatus.Pending}, {(int)OvertimeStatus.Approved})
                    """);
            entity.Property(request => request.Days).HasPrecision(5, 1);
            entity.Property(request => request.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);
            entity.Property(request => request.RejectionReason).HasMaxLength(LeaveRequest.MaxReasonLength);
        });

        modelBuilder.Entity<LeaveComment>(entity =>
        {
            entity.ToTable("LeaveComments");
            entity.Property(comment => comment.Id).ValueGeneratedNever();
            entity.HasIndex(comment => new { comment.LeaveRequestId, comment.CreatedAt, comment.Id })
                .IsDescending(false, true, true);
            entity.HasIndex(comment => comment.AuthorUserId);
            entity.Property(comment => comment.Text).HasMaxLength(LeaveComment.MaxTextLength);
            entity.HasOne<LeaveRequest>()
                .WithMany()
                .HasForeignKey(comment => comment.LeaveRequestId);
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
            // What other systems read, in the order in which it changed
            entity.HasIndex(request => new { request.UpdatedAt, request.Id })
                .HasFilter($"""
                    "Status" IN ({(int)LeaveRequestStatus.Approved}, {(int)LeaveRequestStatus.Cancelled})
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
            IsJson(entity.Property(request => request.DaysByYear)).HasDefaultValueSql("'{}'");
            IsJson(entity.Property(request => request.CarriedOver));
            IsJson(entity.Property(request => request.CompensatoryDays)).HasDefaultValueSql("'{}'");
            // Long leave that waits for HR, which is rare
            entity.HasIndex(request => new { request.ManagerApprovedAt })
                .HasFilter($"""
                    "Status" = {(int)LeaveRequestStatus.Pending} AND "ManagerApprovedAt" IS NOT NULL
                    """);
            entity.Property(request => request.WorkingDays)
                .HasDefaultValue(WorkWeek.MondayToFriday)
                .HasSentinel(WorkWeek.MondayToFriday);
            entity.Property(request => request.HalfDay).HasDefaultValue(HalfDayPart.Full);
            entity.Property(request => request.Version).IsRowVersion();
        });

        modelBuilder.Entity<LeaveDraft>(entity =>
        {
            entity.ToTable("LeaveDrafts");
            entity.HasIndex(draft => draft.EmployeeId);
            entity.Property(draft => draft.LeaveType).HasMaxLength(LeaveTypeDefinition.MaxNameLength);
            entity.Property(draft => draft.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);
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

        modelBuilder.Entity<ActivityArchive>(entity =>
        {
            entity.ToTable("ActivityArchives");
            entity.Property(archive => archive.StorageKey).HasMaxLength(100);
            entity.HasIndex(archive => archive.StorageKey).IsUnique();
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
            entity.Property(p => p.ProrateFirstYear).HasDefaultValue(true).HasSentinel(true);
            entity.Property(p => p.CarryOverExpiry).HasMaxLength(5);
            IsJson(entity.Property(p => p.ServiceSteps)).HasDefaultValueSql("'[]'");
            entity.Property(p => p.SecondApprovalDays).HasPrecision(5, 1);
            entity.Property(p => p.CompensatoryDaysValidFor).HasDefaultValue(90).HasSentinel(90);
            entity.Ignore(p => p.DayRules);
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

    /// <summary>Compares the text, because EF would not see a change inside the object.</summary>
    private static PropertyBuilder<T> IsJson<T>(PropertyBuilder<T> property)
    {
        return property
            .HasColumnType("jsonb")
            .HasConversion(
                value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default),
                json => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Default)!,
                new ValueComparer<T>(
                    (one, other) => JsonSerializer.Serialize(one, JsonSerializerOptions.Default)
                                    == JsonSerializer.Serialize(other, JsonSerializerOptions.Default),
                    value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default).GetHashCode(),
                    value => JsonSerializer.Deserialize<T>(
                        JsonSerializer.Serialize(value, JsonSerializerOptions.Default), JsonSerializerOptions.Default)!));
    }
}

internal static class LeaveTables
{
    extension(AppDbContext db)
    {
        public DbSet<EmployeeProfile> EmployeeProfiles => db.Set<EmployeeProfile>();
        public DbSet<LeaveBalanceChange> LeaveBalanceChanges => db.Set<LeaveBalanceChange>();
        public DbSet<ManagerProfile> ManagerProfiles => db.Set<ManagerProfile>();
        public DbSet<LeaveRequest> LeaveRequests => db.Set<LeaveRequest>();
        public DbSet<LeaveDraft> LeaveDrafts => db.Set<LeaveDraft>();
        public DbSet<ActivityLog> ActivityLogs => db.Set<ActivityLog>();
        public DbSet<ActivityArchive> ActivityArchives => db.Set<ActivityArchive>();
        public DbSet<PublicHoliday> PublicHolidays => db.Set<PublicHoliday>();
        public DbSet<YearlyRollover> YearlyRollovers => db.Set<YearlyRollover>();
        public DbSet<LeaveAttachment> LeaveAttachments => db.Set<LeaveAttachment>();
        public DbSet<ManagerDelegation> ManagerDelegations => db.Set<ManagerDelegation>();
        public DbSet<LeavePolicy> LeavePolicies => db.Set<LeavePolicy>();
        public DbSet<LeaveTypeDefinition> LeaveTypes => db.Set<LeaveTypeDefinition>();
        public DbSet<Department> Departments => db.Set<Department>();
        public DbSet<BlockedPeriod> BlockedPeriods => db.Set<BlockedPeriod>();
        public DbSet<OvertimeRequest> OvertimeRequests => db.Set<OvertimeRequest>();
        public DbSet<LeaveComment> LeaveComments => db.Set<LeaveComment>();
        public DbSet<LeaveReminder> LeaveReminders => db.Set<LeaveReminder>();
        public DbSet<CalendarFeedToken> CalendarFeedTokens => db.Set<CalendarFeedToken>();
    }
}
