# JWT and Role Authorization

[README](../../README.md#architecture) · [Guide](../concepts.md#step-1-registration-and-login) · Authentication & Security

## How does the API verify who is calling and enforce HRAdmin, Manager, and Employee rules?

Because Docker Compose runs two stateless API instances behind Nginx, a user who logs in on Instance 1 may send their next request to Instance 2. Storing sessions in server memory would randomly log users out.

Instead, the API issues signed **JSON Web Tokens (JWT)** using HMAC-SHA256 (`HS256`). Every API instance validates the token signature, issuer, audience, and lifetime locally without hitting the database, then reads the `sub` (user ID) and `role` (`HRAdmin`, `Manager`, or `Employee`) claims to authorize the request.

```mermaid
flowchart LR
    Client["Browser\nAuthorization: Bearer <jwt>"] --> API["ASP.NET Core\nJwtBearer Middleware"]
    API -->|Verify HS256 signature,\nissuer, audience, exp| Claims["ClaimsPrincipal\nsub + username + role"]
    Claims --> Endpoint["Endpoint Guard\nuser.IsRole(...)"]
    Endpoint -->|Authorized| Service["Domain Service\n(scoped to userId/role)"]
    Endpoint -->|Wrong role| F403["403 FORBIDDEN"]
    API -->|Missing/Expired| U401["401 Unauthorized"]
```

## How the project implements it

[TokenService.cs · L30–58](../../backend/Modules/LeaveManagement.Identity/TokenService.cs#L30-L58)

```csharp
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
```

Access tokens live for `JWT_EXPIRY_MINUTES` (default `60` minutes) and embed both `sub` and `ClaimTypes.NameIdentifier` so ASP.NET Core SignalR's `Context.UserIdentifier` works automatically.

[IdentityModule.cs · L34–49](../../backend/Modules/LeaveManagement.Identity/IdentityModule.cs#L34-L49)

```csharp
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    ValidIssuer = configuration["JWT_ISSUER"] ?? "LeaveManagementAPI",
                    ValidAudience = configuration["JWT_AUDIENCE"] ?? "LeaveManagementClient",
                    IssuerSigningKeys = TokenService.AcceptedKeys(configuration),
                    NameClaimType = "username",
                    RoleClaimType = "role"
                };
```

Setting `options.MapInboundClaims = false` preserves the short claim names (`sub`, `username`, `role`) instead of remapping them to legacy XML schema URIs. Beyond coarse role checks in endpoints (`user.IsRole(UserRole.Manager)`), `LeaveRequestService` also checks **object-level ownership**—a manager can only view, approve, or reject requests belonging to employees whose `ManagerId` matches the manager's user ID.

## What happens when it fails?

- **Expired or tampered token**: `JwtBearer` rejects the request with `401 Unauthorized`. In the browser, `authInterceptor` intercepts `401` and attempts a single refresh via `/api/auth/refresh`.
- **Wrong role or non-owned employee**: Endpoints return `403 FORBIDDEN` (or `404` on `GET /api/leave-requests/{id}` when the caller cannot view the request, avoiding existence leakage).
- **SignalR WebSockets**: Browsers cannot attach `Authorization` headers to WebSocket handshakes, so `NotificationsModule` extracts `?access_token=` on `/hubs/notifications` requests. Nginx omits the query string from access logs (`log_format without_query`) and raises `/hubs/` `error_log` to `crit` to avoid logging tokens.
- **Changing the key**: Both signing and verification use `JWT_SECRET` (minimum 32 characters). `TokenService.AcceptedKeys` also accepts `JWT_SECRET_PREVIOUS`, so a [change](../../README.md#change-jwt_secret) signs nobody out. There are no asymmetric keys and no JWKS endpoint. The fallback secret in the code is only for local environments: `ProductionSecrets` refuses to start the API with it anywhere else.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~AdminEndpointTests|FullyQualifiedName~LeaveRequestEndpointTests"
```

Expected result: Tests verify that Employees cannot call Manager/HRAdmin endpoints, Managers cannot approve requests from another manager's team, and unauthenticated calls receive `401`.

Related · [Refresh Token Rotation](refresh-token-rotation.md) · [Role Visibility and Routing](role-visibility-and-routing.md)

---

Previous · [Password Hashing and Registration](password-hashing-and-registration.md) · Next · [Refresh Token Rotation](refresh-token-rotation.md)
