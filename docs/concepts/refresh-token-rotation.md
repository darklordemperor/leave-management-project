# Refresh Token Rotation

[README](../../README.md#query-plans) · [Guide](../concepts.md#step-1-registration-and-login) · Authentication & Security

## How does the system rotate refresh tokens safely with SHA-256 hashes and HttpOnly cookies?

Access tokens expire after 60 minutes. Asking users to re-type their password every hour is disruptive, yet issuing year-long JWTs makes revocation impossible.

A **refresh token** solves this: on login or registration, the API generates 64 cryptographically random bytes, stores its **SHA-256 hash** in `identity."RefreshTokens"` (valid for `REFRESH_TOKEN_EXPIRY_DAYS`, default `7`), and sends the raw token in an `HttpOnly`, `SameSite=Strict` cookie (and response body for non-browser clients). Whenever `/api/auth/refresh` is called, the old token is atomically marked `IsRevoked = true` and a brand-new pair is issued (**rotation**).

```mermaid
sequenceDiagram
    participant B as Browser
    participant AE as AuthEndpoints
    participant AS as AuthService
    participant DB as identity."RefreshTokens"

    B->>AE: POST /api/auth/refresh (HttpOnly cookie)
    AE->>AS: RefreshAsync(rawToken)
    AS->>AS: hash = SHA256(rawToken)
    AS->>DB: UPDATE SET IsRevoked=true\nWHERE TokenHash=hash AND !IsRevoked AND ExpiresAt>now
    alt 0 rows updated (revoked/expired/replayed)
        DB-->>AS: 0 rows
        AS-->>AE: null
        AE-->>B: 401 INVALID_REFRESH_TOKEN
    else 1 row updated
        DB-->>AS: User
        AS->>DB: INSERT new RefreshToken (SHA-256)
        AS-->>AE: New access + refresh tokens
        AE-->>B: 200 OK + Set-Cookie: refreshToken (HttpOnly, SameSite=Strict)
    end
```

## How the project implements it

[AuthRepository.cs · L49–61](../../backend/Modules/LeaveManagement.Identity/AuthRepository.cs#L49-L61)

```csharp
    public async Task<User?> UseRefreshTokenAsync(string tokenHash, DateTime now, CancellationToken cancellationToken)
    {
        var revoked = await dbContext.RefreshTokens
            .Where(token => token.TokenHash == tokenHash && !token.IsRevoked && token.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(token => token.IsRevoked, true), cancellationToken);

        return revoked == 0
            ? null
            : await dbContext.RefreshTokens
                .Where(token => token.TokenHash == tokenHash)
                .Select(token => token.User)
                .SingleAsync(cancellationToken);
    }
```

Because `ExecuteUpdateAsync` executes a single atomic SQL `UPDATE ... WHERE "TokenHash" = ... AND NOT "IsRevoked" AND "ExpiresAt" > now` inside `TransactionRunner.RunAsync`, two simultaneous refresh requests carrying the same token cannot both succeed: PostgreSQL locks the row, the first caller updates `revoked == 1`, and the second caller sees `revoked == 0` and receives `401 INVALID_REFRESH_TOKEN`.

[TokenService.cs · L38–50](../../backend/Modules/LeaveManagement.Identity/TokenService.cs#L38-L50)

```csharp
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
```

Historically, refresh tokens were hashed with BCrypt, forcing linear table scans that took **7.5 seconds** with just 60 active sessions. Migration `AddListIndexesAndFastRefreshTokens` switched to a unique-indexed SHA-256 hash, cutting refresh time to **12 ms** with 5,000 active sessions while remaining cryptographically infeasible to invert because the input has 512 bits of entropy.

## What happens when it fails?

- **Revoked or expired token**: `/api/auth/refresh` returns `401 INVALID_REFRESH_TOKEN`. The frontend clears `AuthStore` and navigates to `/auth/login`.
- **Known limitation (HTTP on localhost)**: The refresh-token cookie is `Secure` by default only in Production, because local Docker runs plain HTTP on port 4200. Behind HTTPS set `COOKIE_SECURE=true`.
- **Stolen tokens**: every token has the `FamilyId` of the sign-in it comes from. When a token comes back more than 30 seconds after it was rotated, two people have it, so the whole family is revoked and the login history gets `RefreshTokenReused`. Within the 30 seconds it only gets `401`, because two tabs may refresh together. An access token that was already issued stays valid until it expires.
- **Signed-in devices**: a family is one signed-in device. `GET /api/auth/sessions` lists them, and `DELETE /api/auth/sessions/{id}` ends one. The access token has the id of its family in the claim `sid`, and every request checks that the family is still there, so the device is out at once and not only when its token expires. An advisory lock on the family keeps a refresh at the same moment from making a new token.
- **Cleanup**: `IdentityCleanupService` deletes expired tokens once a day. Revoked ones stay until they expire, because they reveal the reuse.
- **Page reload**: `AuthStore` holds the access token only in memory. After a reload the route guard `signedIn` calls `/api/auth/refresh` once, so the user stays signed in as long as the cookie is valid.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~AuthEndpointTests"
```

Expected result: Refresh rotation, cookie handling, logout revocation, and invalid-token rejection tests pass.

Related · [Auth Interceptor and Refresh Sharing](auth-interceptor-and-refresh-sharing.md) · [Indexes and Query Plans](indexes-and-query-plans.md)

---

Previous · [JWT and Role Authorization](jwt-and-role-authorization.md) · Next · [Leave Request Lifecycle](leave-request-lifecycle.md)
