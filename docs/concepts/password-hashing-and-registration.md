# Password Hashing and Registration

[README](../../README.md#registration-flow) · [Guide](../concepts.md#step-1-registration-and-login) · Authentication & Security

## How does registration hash passwords with BCrypt and create staff profiles across modules in one transaction?

When a new employee named Suda registers, two modules need to store data at once: `Identity` owns her login credentials (`identity."Users"`), while `Leave` owns her `EmployeeProfile` (name, department, manager assignment, and starting 10 annual / 5 sick days in `leave."EmployeeProfiles"`). If user creation succeeded and profile creation failed, Suda would be able to log in but unable to submit leave.

Registration solves this without coupling `Identity` to `Leave`: `Identity` hashes the password with **BCrypt**, adds the `User` row, invokes every registered `INewUserHandler` (which `Leave` implements to stage the `EmployeeProfile` or `ManagerProfile` on the shared `AppDbContext`), and commits everything in a single `SaveChangesAsync` call.

```mermaid
sequenceDiagram
    participant C as Client
    participant AS as AuthService (Identity)
    participant H as INewUserHandler (Leave)
    participant DB as PostgreSQL

    C->>AS: POST /api/auth/register
    AS->>AS: Validate registerKey, role of the invitation, managerUsername
    AS->>AS: BCrypt.HashPassword(password)
    AS->>DB: Stage identity."Users" + RefreshToken
    AS->>H: handler.HandleAsync(NewUser)
    H->>DB: Stage leave."EmployeeProfiles" (days of the leave policy)
    AS->>DB: SaveChangesAsync (single atomic commit)
    alt Unique violation on Username
        DB-->>AS: Postgres 23505 (IX_Users_Username)
        AS-->>C: 400 Username already exists
    else Success
        DB-->>AS: Committed
        AS-->>C: 200 OK + JWT + HttpOnly refreshToken cookie
    end
```

## How the project implements it

[AuthService.cs · L14–59](../../backend/Modules/LeaveManagement.Identity/AuthService.cs#L14-L59)

```csharp
    public async Task<AuthResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RegisterKey))
        {
            throw new BadHttpRequestException("Register key is required.");
        }

        if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || !Enum.IsDefined(role))
        {
            throw new BadHttpRequestException(InvalidRole);
        }

        if (await repository.UsernameExistsAsync(request.Username, cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        var managerId = await ResolveManagerIdAsync(request, role, cancellationToken);
        var now = DateTime.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = request.Username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = role,
            RegisterKey = request.RegisterKey,
            CreatedAt = now
        };

        repository.AddUser(user);

        var newUser = new NewUser(
            user.Id, role, request.FirstName, request.LastName, request.Department, managerId, now);
        foreach (var handler in newUserHandlers)
        {
            await handler.HandleAsync(newUser, cancellationToken);
        }

        var result = IssueTokens(user);
        if (!await repository.TrySaveNewUserAsync(cancellationToken))
        {
            throw new BadHttpRequestException("Username already exists.");
        }

        return result;
    }
```

The snippet is shortened: the role also has to be the one of the invitation, so only an HR admin can make somebody an `HRAdmin`. The first one is seeded in `IdentityModel` (`hradmin`). Passwords are never stored in plain text—`BCrypt.Net.BCrypt.HashPassword` generates a salted adaptive hash, and `LoginAsync` verifies passwords with `BCrypt.Net.BCrypt.Verify`.

[AuthRepository.cs · L164–179](../../backend/Modules/LeaveManagement.Identity/AuthRepository.cs#L164-L179)

```csharp
    public async Task<bool> TrySaveNewUserAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_Users_Username"
        })
        {
            return false;
        }
    }
```

Even if five concurrent requests try to register the exact same username simultaneously and all pass the initial `UsernameExistsAsync` check, the unique index `IX_Users_Username` in PostgreSQL rejects the four losers with SQLSTATE `23505`, which `TrySaveNewUserAsync` turns into a clean `400 Bad Request`.

## What happens when it fails?

- **Missing manager**: If an employee passes a `managerUsername` that does not belong to an existing `Manager` account, registration aborts with `400 Manager username was not found.` before writing anything.
- **Invitation only**: `registerKey` has to be an unused, unexpired invitation of an HR admin, for the same role. Otherwise registration answers `400 Invitation code is invalid or expired.`
- **Known limitation (password policy)**: Accounts are locked for a while after several wrong passwords, and Nginx limits login and registration (`10r/m`, burst `10`). `PasswordRules` refuses short, common, and username-like passwords, but does not ask a service for leaked ones.
- **Two-step sign-in**: users can also require a code of an authenticator app (`TwoFactorService`, RFC 6238). Each code works once, wrong ones count like wrong passwords, and the secret is encrypted because the API has to read it.

## What to check

```bash
dotnet test LeaveManagement.slnx --filter "FullyQualifiedName~AuthEndpointTests|FullyQualifiedName~Registering_the_same_username_at_the_same_time_creates_one_account"
```

Expected result: Registration, manager lookup, duplicate username race, and login tests pass against Testcontainers PostgreSQL.

Related · [JWT and Role Authorization](jwt-and-role-authorization.md) · [Refresh Token Rotation](refresh-token-rotation.md)

---

Previous · [API Envelope and Error Handling](api-envelope-and-error-handling.md) · Next · [JWT and Role Authorization](jwt-and-role-authorization.md)
