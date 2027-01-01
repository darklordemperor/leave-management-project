using LeaveManagement.Shared.Api;

namespace LeaveManagement.API;

/// <summary>Anyone can read the secrets in this repository, so nothing but a local environment may start with them.</summary>
public static class ProductionSecrets
{
    private static readonly string[] Published =
    [
        "your-super-secret-key-minimum-32-characters",
        "replace-with-a-minimum-32-character-secret",
        "secret123",
        "your_database_password"
    ];

    /// <exception cref="InvalidOperationException">A secret is missing, too short, or published.</exception>
    public static void Check(IHostEnvironment environment, IConfiguration configuration)
    {
        if (environment.IsLocal())
        {
            return;
        }

        if (configuration["JWT_SECRET"] is not { Length: >= 32 } secret || Published.Contains(secret))
        {
            throw new InvalidOperationException(
                "Set JWT_SECRET to a random text of at least 32 characters, for example from: openssl rand -hex 32");
        }

        if (configuration["TWO_FACTOR_KEY"] is { Length: > 0 and < 32 })
        {
            throw new InvalidOperationException("Set TWO_FACTOR_KEY to a random text of at least 32 characters, or leave it out.");
        }

        if (configuration["POSTGRES_PASSWORD"] is not { Length: > 0 } password || Published.Contains(password))
        {
            throw new InvalidOperationException("Set POSTGRES_PASSWORD to a password that is not in the documentation.");
        }
    }
}
