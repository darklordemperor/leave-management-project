using System.Reflection;
using LeaveManagement.Admin;
using LeaveManagement.API.Data;
using LeaveManagement.API.Tests.Infrastructure;
using LeaveManagement.Identity;
using LeaveManagement.Leave;
using LeaveManagement.Notifications;
using LeaveManagement.Shared;
using Microsoft.EntityFrameworkCore;

namespace LeaveManagement.API.Tests.Architecture;

/// <summary>
/// The compiler already keeps modules apart, because their code is internal. These tests notice when somebody makes
/// something public, or lets a module use another one that it should not know.
/// </summary>
public sealed class ModuleBoundaryTests
{
    /// <summary>Every module and the modules it may use. Add a line here only on purpose, and never a circle.</summary>
    private static readonly Dictionary<Type, Type[]> Allowed = new()
    {
        [typeof(SharedModule)] = [],
        [typeof(IdentityModule)] = [typeof(SharedModule)],
        [typeof(LeaveModule)] = [typeof(SharedModule), typeof(IdentityModule)],
        [typeof(NotificationsModule)] = [typeof(SharedModule), typeof(LeaveModule)],
        [typeof(AdminModule)] = [typeof(SharedModule), typeof(IdentityModule), typeof(LeaveModule)]
    };

    private static readonly Dictionary<Assembly, string> Schemas = new()
    {
        [typeof(SharedModule).Assembly] = "messaging",
        [typeof(IdentityModule).Assembly] = "identity",
        [typeof(LeaveModule).Assembly] = "leave",
        [typeof(NotificationsModule).Assembly] = "notifications"
    };

    public static TheoryData<Type> Modules => [.. Allowed.Keys];

    [Theory]
    [MemberData(nameof(Modules))]
    public void A_module_uses_only_the_modules_it_may(Type module)
    {
        var used = module.Assembly.GetReferencedAssemblies()
            .Select(assembly => assembly.Name!)
            .Where(name => name.StartsWith("LeaveManagement.", StringComparison.Ordinal));

        Assert.Subset(
            Allowed[module].Select(other => other.Assembly.GetName().Name!).ToHashSet(),
            used.ToHashSet());
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void A_module_shows_others_only_its_contracts(Type module)
    {
        if (module == typeof(SharedModule))
        {
            return; // Everything public there is for the modules
        }

        var name = module.Assembly.GetName().Name;
        var leaks = module.Assembly.GetExportedTypes()
            .Where(type => type != module && type.Namespace != $"{name}.Contracts")
            .Select(type => type.FullName);

        Assert.Empty(leaks);
    }

    [Fact]
    public void Every_table_is_in_the_schema_of_its_module()
    {
        using var db = NewContext();

        Assert.All(db.Model.GetEntityTypes(), entity =>
            Assert.Equal(Schemas[entity.ClrType.Assembly], entity.GetSchema()));
    }

    [Fact]
    public void No_foreign_key_leaves_its_module()
    {
        using var db = NewContext();

        Assert.All(db.Model.GetEntityTypes().SelectMany(entity => entity.GetForeignKeys()), key =>
            Assert.Equal(key.DeclaringEntityType.GetSchema(), key.PrincipalEntityType.GetSchema()));
    }

    [Fact]
    public void The_migrations_are_up_to_date_with_the_modules()
    {
        using var db = NewContext();

        Assert.False(db.Database.HasPendingModelChanges(), "Run dotnet ef migrations add");
    }

    private static LeaveManagementDbContext NewContext() => PostgresServer.NewContext("Host=nowhere");
}
