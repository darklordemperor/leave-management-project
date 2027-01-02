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
            entity.Property(pref => pref.SummaryEmail).HasDefaultValue(SummaryEmail.Off);
            // Few people get one
            entity.HasIndex(pref => pref.LastSummaryOn).HasFilter($"""
                "SummaryEmail" <> {(int)SummaryEmail.Off}
                """);
        });

        modelBuilder.Entity<OutgoingMessage>(entity =>
        {
            entity.ToTable("OutgoingMessages");
            // Nearly always empty, and the sender looks every few seconds
            entity.HasIndex(message => message.NextAttemptAt);
        });

        modelBuilder.Entity<PushSubscription>(entity =>
        {
            entity.ToTable("PushSubscriptions");
            entity.HasIndex(subscription => subscription.Endpoint).IsUnique();
            entity.HasIndex(subscription => subscription.UserId);
            entity.Property(subscription => subscription.Endpoint).HasMaxLength(PushSubscription.MaxEndpointLength);
            entity.Property(subscription => subscription.P256dh).HasMaxLength(100);
            entity.Property(subscription => subscription.Auth).HasMaxLength(50);
            entity.Property(subscription => subscription.Language).HasMaxLength(NotificationPreference.MaxLanguageLength);
        });

        modelBuilder.Entity<DeadLetter>(entity =>
        {
            entity.ToTable("DeadLetters");
            entity.Property(letter => letter.Error).HasMaxLength(DeadLetter.MaxErrorLength);
            entity.HasIndex(letter => new { letter.FailedAt, letter.Id }).IsDescending();
        });

        modelBuilder.Entity<Webhook>(entity =>
        {
            entity.ToTable("Webhooks");
            entity.Property(webhook => webhook.Name).HasMaxLength(Webhook.MaxNameLength);
            entity.Property(webhook => webhook.Url).HasMaxLength(Webhook.MaxUrlLength);
            entity.Property(webhook => webhook.EncryptedSecret).HasMaxLength(200);
        });

        modelBuilder.Entity<WebhookDelivery>(entity =>
        {
            entity.ToTable("WebhookDeliveries");
            entity.HasOne<Webhook>().WithMany().HasForeignKey(delivery => delivery.WebhookId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(delivery => new { delivery.WebhookId, delivery.EventId }).IsUnique();
            // The list of webhooks shows the last delivered one, and counts the few that are not
            entity.HasIndex(delivery => new { delivery.WebhookId, delivery.DeliveredAt });
            entity.Property(delivery => delivery.Type).HasMaxLength(50);
            entity.Property(delivery => delivery.LastError).HasMaxLength(WebhookDelivery.MaxErrorLength);
            // Nearly always empty, and the sender looks every few seconds
            entity.HasIndex(delivery => delivery.NextAttemptAt).HasFilter("""
                "NextAttemptAt" IS NOT NULL
                """);
        });
    }
}

internal static class NotificationTables
{
    extension(AppDbContext db)
    {
        public DbSet<Notification> Notifications => db.Set<Notification>();
        public DbSet<NotificationPreference> NotificationPreferences => db.Set<NotificationPreference>();
        public DbSet<OutgoingMessage> OutgoingMessages => db.Set<OutgoingMessage>();
        public DbSet<PushSubscription> PushSubscriptions => db.Set<PushSubscription>();
        public DbSet<DeadLetter> DeadLetters => db.Set<DeadLetter>();
        public DbSet<Webhook> Webhooks => db.Set<Webhook>();
        public DbSet<WebhookDelivery> WebhookDeliveries => db.Set<WebhookDelivery>();
    }
}
