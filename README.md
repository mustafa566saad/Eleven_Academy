# Eleven Academy Backend

## Local Development Setup

### Prerequisites
- Docker Desktop
- .NET 10 SDK

### Setting Secrets (required before first run)

All sensitive values are **excluded from appsettings.json**. Use `dotnet user-secrets` for local development:

```bash
cd d:\projects\Eleven_Academy

dotnet user-secrets set "Jwt:Key" "<your-random-key-at-least-32-bytes>" --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Email" "admin@example.com"            --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Password" "YourStr0ng!Password"       --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:FirstName" "Super"                    --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:LastName" "Admin"                     --project src/Eleven.Api
dotnet user-secrets set "SuperAdmin:Phone" "+1234567890"                  --project src/Eleven.Api
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=ElevenAcademy;User Id=sa;Password=<SA_PASSWORD>;TrustServerCertificate=true" --project src/Eleven.Api
```

### Docker Compose

Copy `.env.example` to `.env` and fill in your values, then:

```bash
docker compose up -d   # starts SQL Server
dotnet run --project src/Eleven.Api
```

> **Never commit `.env`, `appsettings.*.local.json`, or `secrets.json` to source control.**
> These are listed in `.gitignore`.

### Running Tests

```bash
dotnet test                                      # all tests
dotnet test tests/Eleven.Domain.Tests            # unit tests only
dotnet test tests/Eleven.Api.IntegrationTests    # integration tests (uses in-memory config)
```

### Environment Variables Reference

| Variable | Description |
|---|---|
| `Jwt__Key` | JWT signing key, min 32 UTF-8 bytes |
| `SA_PASSWORD` | SQL Server SA password |
| `SUPERADMIN_EMAIL` | Seed super-admin email |
| `SUPERADMIN_PASSWORD` | Seed super-admin password |
| `SUPERADMIN_FIRSTNAME` | Seed super-admin first name |
| `SUPERADMIN_LASTNAME` | Seed super-admin last name |
| `SUPERADMIN_PHONE` | Seed super-admin phone |
| `CORS_ORIGIN` | Allowed frontend origin, e.g. `http://localhost:4200` |
