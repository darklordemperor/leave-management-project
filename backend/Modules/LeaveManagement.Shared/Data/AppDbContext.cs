using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Shared.Data;

/// <summary>
/// One database for all modules, so a change can span them in one transaction. The entities are internal to their module:
/// it is the only one that can ask for them.
/// </summary>
public abstract class AppDbContext(DbContextOptions options, IEnumerable<IModuleModel> modules) : DbContext(options)
{
    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var module in modules)
        {
            module.Configure(modelBuilder);

            foreach (var entity in modelBuilder.Model.GetEntityTypes()
                         .Where(entity => entity.ClrType.Assembly == module.GetType().Assembly))
            {
                entity.SetSchema(module.Schema);
            }
        }
    }
}
