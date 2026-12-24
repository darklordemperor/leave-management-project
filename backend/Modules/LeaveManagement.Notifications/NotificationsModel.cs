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
    }
}

internal static class NotificationTables
{
    extension(AppDbContext db)
    {
        public DbSet<Notification> Notifications => db.Set<Notification>();
    }
}
