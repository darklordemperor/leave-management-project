using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LeaveManagement.Identity.Domain;
using LeaveManagement.Shared.Security;
using Microsoft.IdentityModel.Tokens;

namespace LeaveManagement.Identity;

internal sealed class TokenService(IConfiguration configuration)
{
    public const string SessionClaim = "sid";

    public static string SecretOf(IConfiguration configuration) => SecretBox.JwtSecretOf(configuration);

    /// <summary>
    /// The keys of tokens that are accepted. The one before JWT_SECRET only for a while after a change, so that nobody is
    /// thrown out. New tokens are always signed with JWT_SECRET.
    /// </summary>
    public static IReadOnlyList<SecurityKey> AcceptedKeys(IConfiguration configuration)
    {
        string?[] secrets = [SecretOf(configuration), configuration["JWT_SECRET_PREVIOUS"]];
        return [.. secrets.Where(secret => !string.IsNullOrEmpty(secret))
            .Select(secret => new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret!)))];
    }

    /// <param name="user">Who signs in.</param>
    /// <param name="sessionId">The family of the refresh token, so that the token ends together with the session.</param>
    public string CreateAccessToken(User user, Guid? sessionId = null)
    {
        var secret = SecretOf(configuration);
        var issuer = configuration["JWT_ISSUER"] ?? "LeaveManagementAPI";
        var audience = configuration["JWT_AUDIENCE"] ?? "LeaveManagementClient";
        var expiryMinutes = int.TryParse(configuration["JWT_EXPIRY_MINUTES"], out var minutes) ? minutes : 60;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));

        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim("username", user.Username),
            new Claim("role", user.Role.ToString())
        };
        if (sessionId is not null)
        {
            claims.Add(new Claim(SessionClaim, sessionId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expiryMinutes),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public string CreateRefreshToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
    }

    /// <summary>
    /// A fast hash that an index can find. Slow ones like BCrypt protect passwords, which people choose; nobody can guess
    /// 64 random bytes.
    /// </summary>
    public static string HashRefreshToken(string rawRefreshToken)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawRefreshToken)));
    }
}
