using LeaveManagement.Shared.Data;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Data;

/// <summary>Puts the tables of all modules together, so that there is one history of migrations.</summary>
public sealed class LeaveManagementDbContext(
    DbContextOptions<LeaveManagementDbContext> options,
    IEnumerable<IModuleModel> modules) : AppDbContext(options, modules);
