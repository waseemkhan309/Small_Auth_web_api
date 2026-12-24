# Auth API — Architecture, Strategy & Decisions

## 1. Folder Structure

```
Auth_web_api/
├─ Controllers/                  HTTP endpoints only (thin controllers)
│  └─ AuthController.cs
├─ DTOs/                         Request/response contracts (never expose entities)
│  ├─ RegisterRequest.cs
│  ├─ LoginRequest.cs
│  ├─ RefreshTokenRequest.cs
│  ├─ UserResponse.cs
│  └─ AuthResponse.cs
├─ Services/
│  ├─ Interfaces/
│  │  ├─ IAuthService.cs
│  │  └─ ITokenService.cs
│  └─ Implementations/
│     ├─ AuthService.cs          Business rules (register, login, lockout, refresh, revoke)
│     └─ TokenService.cs         JWT access tokens, refresh token generation + hashing
├─ Repositories/
│  ├─ Interfaces/
│  │  ├─ IUnitOfWork.cs
│  │  ├─ IUserRepository.cs
│  │  ├─ IRoleRepository.cs
│  │  └─ IRefreshTokenRepository.cs
│  └─ Implementations/
│     ├─ UserRepository.cs
│     ├─ RoleRepository.cs
│     └─ RefreshTokenRepository.cs
├─ Data/
│  ├─ AppDbContext.cs            DbSets + IUnitOfWork + ApplyConfigurationsFromAssembly
│  └─ Configurations/            IEntityTypeConfiguration<T> per entity
├─ Models/                       EF Core entities + UserTokenPurpose enum
├─ Options/
│  └─ JwtOptions.cs              Strongly typed "Jwt" config section
├─ Exception/
│  ├─ ApiException.cs
│  ├─ BadRequestException.cs
│  ├─ UnauthorizedException.cs
│  ├─ ForbiddenException.cs
│  ├─ NotFoundException.cs
│  ├─ ConflictException.cs
│  └─ GlobalExceptionHandler.cs  IExceptionHandler -> ProblemDetails
├─ ExtensionMethod/
│  ├─ RepositoryExtensions.cs    AddRepositories() DI extension
│  └─ ServiceExtensions.cs       AddServices() DI extension
├─ Docs/
│  └─ ARCHITECTURE.md            This document
└─ tests/
   └─ Auth_web_api.Tests/        xUnit v3 unit tests
      ├─ Controllers/
      ├─ Services/
      ├─ Repositories/
      └─ TestHelpers/
```

## 2. Layered Flow

```
HTTP Request
  -> AuthController        (validation attributes, HTTP status codes, no business logic)
    -> IAuthService        (business rules, throws typed ApiException)
      -> Repositories      (EF Core queries, eager loading, change tracking)
        -> AppDbContext    (PostgreSQL / Npgsql, Unit of Work)
```

- Controllers depend only on service interfaces.
- Services depend only on repository interfaces, `IUnitOfWork`, `IPasswordHasher<User>`, `ITokenService`, and `IOptions<JwtOptions>`.
- Repositories are the only classes that touch `AppDbContext` directly.
- This keeps each layer independently unit-testable (mocks at the service layer, EF InMemory at the repository layer).

## 3. Repository Pattern Decisions

- **Specific repository interfaces** (`IUserRepository`, `IRoleRepository`, `IRefreshTokenRepository`) instead of a generic repository. Each interface exposes only the operations the app actually needs, which keeps queries meaningful and tests precise.
- **Unit of Work**: repositories add/update entities in the change tracker but do **not** call `SaveChangesAsync`. `AppDbContext` implements `IUnitOfWork`; services call `SaveChangesAsync` once per business operation. This makes multi-entity operations (e.g. revoke old refresh token + insert new one) atomic in a single transaction.
- **Eager loading inside repositories**: role/permission graphs needed for JWT claims are loaded via `Include/ThenInclude` in the repository, so services never deal with lazy-loading surprises.
- **Entities are tracked** (no `AsNoTracking`) because login/refresh flows mutate the loaded user and token.

## 4. Entity / EF Core Configuration Decisions

- Each entity has its own `IEntityTypeConfiguration<T>` in `Data/Configurations/`.
- `AppDbContext.OnModelCreating` calls `modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly)`, so new configuration classes are picked up automatically without editing the context.
- Column types: `DateTimeOffset` + `timestamptz` for PostgreSQL timestamps, `Guid` primary keys with `ValueGeneratedNever()` (IDs generated in the model with `Guid.NewGuid()`), unique indexes on `Users.Email`, `Roles.Name`, `Permissions.Name`, `RefreshTokens.TokenHash`, and unique composite indexes on join tables (`UserRoles(UserId, RoleId)`, `RolePermissions(RoleId, PermissionId)`).
- The models were later changed to `Guid` keys for all entities and to give join tables their own `Id`; configurations were updated to match (PK on `Id`, uniqueness enforced with unique composite indexes).
- Email is normalized to lowercase in `AuthService` before lookup/storage, so the unique index behaves case-insensitively at the application level.

## 5. Auth Flow & Security Decisions

### Register — `POST /api/auth/register` → `201 Created`
1. Normalize email (trim + lowercase).
2. Reject duplicates with `409 Conflict`.
3. Hash password with ASP.NET Core `PasswordHasher<User>` (PBKDF2).
4. Assign default `"User"` role; create the role if it does not exist yet.
5. Persist user + role assignment in one `SaveChangesAsync`.

### Login — `POST /api/auth/login` → `200 OK`
1. Look up user by normalized email; unknown email → `401` (same message as wrong password to avoid account enumeration).
2. Inactive account → `403`.
3. Active lockout → `401` without checking password.
4. Wrong password → increment `FailedLoginCount`; when it reaches `Jwt:MaxFailedLoginAttempts`, set `LockoutEndsAt = now + LockoutMinutes` and reset the counter. Changes are saved before throwing `401`.
5. Success → reset lockout state, update `UpdatedAt`, issue JWT access token + opaque refresh token.

### Tokens
- **Access token**: JWT (HMAC-SHA256) with `sub`, `email`, `jti`, `name`, `role` claims (one per role), and `permission` claims (one per permission via role → role permissions). Lifetime `Jwt:AccessTokenMinutes` (default 15).
- **Refresh token**: 64 cryptographically random bytes (`RandomNumberGenerator`), Base64-encoded for the client. Only its SHA-256 hex hash is stored in `RefreshTokens.TokenHash` — a database leak does not expose usable tokens. Lifetime `Jwt:RefreshTokenDays` (default 7).
- **Rotation**: `POST /api/auth/refresh` marks the presented token `RevokedAt = now`, issues a new access + refresh pair and saves both changes in one transaction. Revoked, expired, unknown, or inactive-user tokens → `401`.
- **Revoke**: `POST /api/auth/revoke` is idempotent — unknown or already-revoked tokens still return `204`.
- `JwtBearerOptions.MapInboundClaims = false` is set so claim names (`sub`, `email`) stay as emitted and match what `TokenService` writes.

### Global Exception Handling
- `GlobalExceptionHandler : IExceptionHandler` is registered with `AddExceptionHandler` + `AddProblemDetails` and wired via `app.UseExceptionHandler()` as the first middleware.
- `ApiException` subclasses map to status codes: `BadRequestException` 400, `UnauthorizedException` 401, `ForbiddenException` 403, `NotFoundException` 404, `ConflictException` 409.
- All responses use RFC 7807 `ProblemDetails` (`status`, `title`, `detail`, `instance`, optional `errors`).
- Handled API exceptions log at `Warning`; unexpected exceptions log at `Error` and hide the message outside Development.

## 6. Testing Strategy

Test project: **xUnit v3** (`xunit.v3`) + **Moq** for service/controller dependencies + **EF Core InMemory** for repository tests.

| Layer | Test approach | Why |
|---|---|---|
| Controllers (`Controllers/AuthControllerTests.cs`) | Mock `IAuthService`; assert return types, status codes, payloads and that exceptions propagate to the global handler | Verifies HTTP contract without spinning up a server |
| Services (`Services/AuthServiceTests.cs`, `Services/TokenServiceTests.cs`) | Mock repositories/UoW/token service; real `PasswordHasher<User>`; assert business rules, lockout, token rotation, hashing, JWT claims | Business logic is the highest-risk area; real hasher validates password flow end-to-end |
| Repositories (`Repositories/*Tests.cs`) | Real `AppDbContext` against EF InMemory (unique DB name per test) | Verifies LINQ queries, eager loading (`Include/ThenInclude`), indexing behavior at EF level, and updates |

- **42 tests** covering register (success/duplicate/role creation), login (success/wrong password/lockout/inactive/unknown email), refresh (valid/unknown/revoked/expired/inactive/blank), revoke (valid/already revoked/unknown/blank), JWT contents + validation + expiry + deduplication, refresh token uniqueness + SHA-256 hashing, and repository CRUD + include graphs.
- **EF InMemory limitation**: it does not enforce unique indexes or relational constraints, so DB-level uniqueness is covered by configuration + service checks, not these tests. Integration tests with a real PostgreSQL container (e.g. Testcontainers) are the recommended next step.
- Test project was moved from `../xUnit` (outside the git repo) to `tests/Auth_web_api.Tests`, renamed, given a `ProjectReference` to the API, and `global.json` now opts `dotnet test` into `Microsoft.Testing.Platform` (required by xUnit v3 on .NET 10 SDK).
- `Auth_web_api.csproj` excludes `tests/**` from default item globs so the web project does not compile test files.

## 7. Run Commands

```bash
dotnet restore
dotnet build Auth_web_api.slnx
dotnet test Auth_web_api.slnx

# Migrations (after installing dotnet-ef)
dotnet ef migrations add InitialCreate
dotnet ef database update
dotnet run

# Development URLs
# OpenAPI JSON: http://localhost:<port>/openapi/v1.json
# Scalar UI:    http://localhost:<port>/scalar/v1
```

## 8. Next Steps / Recommendations

- Replace the development JWT key and database credentials in `appsettings.json` with user-secrets/environment variables before deploying.
- Add integration tests with `WebApplicationFactory<Program>` + PostgreSQL test container.
- Add email confirmation / password reset endpoints using the `UserTokenPurpose` enum and a `UserTokens` table.
- Add endpoint-level authorization policies for the `permission` claims, and rate limiting on auth endpoints.
- Add refresh-token cleanup job for expired/revoked rows.
