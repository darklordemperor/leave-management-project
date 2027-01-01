using LeaveManagement.Notifications.Domain;
using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Notifications;

internal sealed class NotificationsModel : IModuleModel
{
    public string Schema => "notifications";

    public void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("Notifications");
            entity.HasIndex(notification => new
                {
                    notification.UserId, notification.IsRead, notification.CreatedAt, notification.Id
                })
                .IsDescending(false, false, true, true);
            // A whole rejection reason, which has at most 1000 characters, and the sentence around it
            entity.Property(notification => notification.Message).HasMaxLength(1200);
            entity.Property(notification => notification.IsRead).HasDefaultValue(false);
        });

        modelBuilder.Entity<NotificationPreference>(entity =>
        {
            entity.ToTable("NotificationPreferences");
            entity.HasKey(pref => pref.UserId);
            entity.Property(pref => pref.EmailAddress).HasMaxLength(NotificationPreference.MaxEmailLength);
            entity.Property(pref => pref.EmailCodeHash).HasMaxLength(64);
            entity.Property(pref => pref.EmailEnabled).HasDefaultValue(false);
            entity.Property(pref => pref.Language).HasMaxLength(NotificationPreference.MaxLanguageLength).HasDefaultValue("en");
        });
    }
}

internal static class NotificationTables
{
    extension(AppDbContext db)
    {
        public DbSet<Notification> Notifications => db.Set<Notification>();
        public DbSet<NotificationPreference> NotificationPreferences => db.Set<NotificationPreference>();
    }
}
