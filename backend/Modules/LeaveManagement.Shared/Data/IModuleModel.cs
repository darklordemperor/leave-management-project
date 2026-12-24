using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.Shared.Data;

/// <summary>The tables of one module. They live in a schema of their own, and no other module may touch them.</summary>
public interface IModuleModel
{
    string Schema { get; }

    void Configure(ModelBuilder modelBuilder);
}
