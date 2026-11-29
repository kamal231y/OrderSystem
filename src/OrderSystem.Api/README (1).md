# OrderSystem

A small REST API for an order system, built with ASP.NET Core (.NET 8), Entity Framework Core and SQLite. It provides JWT authentication with Customer and Admin roles, product management, order placement with stock control, and a one-way order status workflow.

This README explains how to set up and run the project on your own machine. For the API endpoints, business rules and assumptions, see the main submission README.

## 1. Prerequisites

| Tool | Version | Check | Notes |
| --- | --- | --- | --- |
| .NET 8 SDK | 8.0.x | `dotnet --version` | Required. Download from https://dotnet.microsoft.com/download/dotnet/8.0 |
| Git | any | `git --version` | Optional, for version control |
| IDE | any | — | Visual Studio 2022 (17.8+), VS Code with the C# Dev Kit, or JetBrains Rider |

No database server is needed. SQLite is file-based and the database file is created automatically on first run.

## 2. Project layout

```
OrderSystem/
├── OrderSystem.sln                 Solution file (open this in your IDE)
├── src/
│   └── OrderSystem.Api/            Web API project
│       ├── Controllers/            HTTP endpoints
│       ├── Domain/                 Entities and enums
│       ├── Data/                   EF Core DbContext, migrations, seed data
│       ├── Services/               Business logic (orders, products)
│       ├── Dtos/                   Request and response models
│       ├── Middleware/             Global exception handling
│       ├── Program.cs              Startup and dependency injection
│       └── appsettings*.json       Configuration
└── tests/
    └── OrderSystem.Tests/          xUnit tests for the order logic
```

## 3. First-time setup

Run these commands from the folder that contains `OrderSystem.sln`.

**Step 1: Restore packages and build**

```bash
dotnet restore
dotnet build
```

**Step 2: Set the JWT signing key (required)**

The JWT key is a secret and is deliberately not stored in any file in this project. Store it locally with .NET user secrets:

```bash
dotnet user-secrets init --project src/OrderSystem.Api
dotnet user-secrets set "Jwt:Key" "replace-with-a-random-string-of-at-least-32-characters" --project src/OrderSystem.Api
```

To generate a random key on macOS or Linux:

```bash
openssl rand -base64 48
```

On Windows PowerShell:

```powershell
[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Maximum 256 }))
```

Alternatively, set an environment variable instead of user secrets. The double underscore maps to the `:` in the configuration key:

```bash
export Jwt__Key="your-key-here"          # macOS / Linux
$env:Jwt__Key = "your-key-here"          # Windows PowerShell
```

**Step 3: Trust the local HTTPS certificate (first time only)**

```bash
dotnet dev-certs https --trust
```

Click **Yes** if your OS asks you to confirm.

## 4. Running the API

```bash
dotnet run --project src/OrderSystem.Api
```

Or, from the API folder:

```bash
cd src/OrderSystem.Api
dotnet run
```

By default the API listens on:

- `https://localhost:5001`
- `http://localhost:5000`

On first startup the database file `ordersystem.db` is created, the schema is applied and the seed users are inserted. Watch the console for errors at this step.

From Visual Studio, set `OrderSystem.Api` as the startup project and press F5. From VS Code or Rider, use the run configuration for the `OrderSystem.Api` project.

### Quick check

Once the API is running, log in with a seeded user:

```bash
curl -k -X POST https://localhost:5001/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"customer@example.com","password":"Customer@123"}'
```

A successful response contains a JWT. Use it in the `Authorization: Bearer <token>` header for protected endpoints.

The seeded credentials are listed in the main submission README. If they don't match what you see, check the seed data in `Data/AppDbContext.cs`.

## 5. Running the tests

```bash
dotnet test
```

Or from the test project folder:

```bash
cd tests/OrderSystem.Tests
dotnet test
```

The tests run against the order logic only. They do not need the API to be running, the JWT key, or a database file.

## 6. Configuration

| Setting | Where | Purpose | Default |
| --- | --- | --- | --- |
| `ConnectionStrings:Default` | `appsettings.json` | SQLite database file | `Data Source=ordersystem.db` |
| `Jwt:Issuer` | `appsettings.json` | Token issuer | `OrderSystem` |
| `Jwt:Audience` | `appsettings.json` | Token audience | `OrderSystem` |
| `Jwt:ExpiryMinutes` | `appsettings.json` | Token lifetime | `60` |
| `Jwt:Key` | User secrets or environment variable | Token signing key (required, never committed) | none |
| `ASPNETCORE_ENVIRONMENT` | Environment variable | `Development`, `Staging` or `Production` | `Development` when run locally |

Settings are read in this order, and later sources override earlier ones: `appsettings.json`, then `appsettings.{Environment}.json`, then user secrets (in Development), then environment variables.

## 7. Database

- The database is a single file, `ordersystem.db`, created in the working directory the API runs from.
- To reset the database to a clean state, stop the API, delete `ordersystem.db`, and start it again. The schema and seed data are recreated.
- To inspect the data, open the file with a SQLite browser such as DB Browser for SQLite, or the SQLite extension in VS Code.

### Working with migrations (optional)

Migrations are applied automatically at startup. To create a new migration after changing the entities, install the EF Core CLI tool once:

```bash
dotnet tool install --global dotnet-ef
```

Then, from the solution folder:

```bash
dotnet ef migrations add <MigrationName> --project src/OrderSystem.Api --startup-project src/OrderSystem.Api
```

## 8. Troubleshooting

| Problem | Likely cause | Fix |
| --- | --- | --- |
| `dotnet: command not found` | .NET SDK not installed or not on PATH | Install the .NET 8 SDK and open a new terminal |
| `The SDK 'Microsoft.NET.Sdk' ... 8.0` error | Wrong SDK version installed | Run `dotnet --list-sdks` and install .NET 8 |
| Startup fails with a missing `Jwt:Key` error | User secret or environment variable not set | Complete Step 2 in section 3 |
| Browser or curl shows an SSL certificate error | Local HTTPS certificate not trusted | Run `dotnet dev-certs https --trust` and restart the API. For curl, add `-k` |
| `address already in use` on port 5000 or 5001 | Another app or an earlier API instance is running | Stop the other process, or change the ports in `Properties/launchSettings.json` |
| `database is locked` | The database file is open in another program or an earlier instance is still running | Close the other program or stop the other API instance |
| Login returns 401 | Wrong email or password | Check the seeded credentials in the main README |
| `dotnet ef` not found | EF Core CLI not installed | Run `dotnet tool install --global dotnet-ef` |
| Tests show no results | Test project not built | Run `dotnet build` first, then `dotnet test` |

## 9. Next steps

Once the setup works, the code is ready for implementation. The `TODO` comments in these files mark what to build:

- `Domain/Entities.cs`: entities and enums
- `Data/AppDbContext.cs`: DbContext, relationships and seed data
- `Program.cs`: dependency injection, JWT authentication, migrations and middleware
- `Services/OrderService.cs`: order business rules
- `Middleware/ExceptionHandlingMiddleware.cs`: consistent error responses
- `tests/OrderSystem.Tests/OrderServiceTests.cs`: order logic tests
