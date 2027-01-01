namespace LeaveManagement.Shared.Api;

public static class HostEnvironmentExtensions
{
    /// <summary>A developer's computer or a test, where well-known passwords and plain HTTP are fine.</summary>
    public static bool IsLocal(this IHostEnvironment environment)
    {
        return environment.IsDevelopment()
            || environment.IsEnvironment("Testing")
            || environment.IsEnvironment("Docker");
    }
}
