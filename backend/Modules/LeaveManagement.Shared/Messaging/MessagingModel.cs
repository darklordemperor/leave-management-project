using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Shared.Messaging;

internal sealed class MessagingModel : IModuleModel
{
    public string Schema => "messaging";

    public void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxEvent>(entity =>
        {
            entity.ToTable("OutboxEvents");
            entity.HasKey(e => e.Sequence);
            entity.Property(e => e.Sequence).UseIdentityAlwaysColumn();
            entity.HasIndex(e => e.EventId).IsUnique();
            entity.Property(e => e.Topic).HasMaxLength(200);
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

internal static class MessagingTables
{
    extension(AppDbContext db)
    {
        public DbSet<OutboxEvent> OutboxEvents => db.Set<OutboxEvent>();
    }
}
