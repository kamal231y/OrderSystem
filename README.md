# OrderSystem

A REST API for a simple order management system built with ASP.NET Core (.NET 8), Entity Framework Core, SQLite, and JWT authentication.

## Quick Start

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### 1. Configure the JWT signing key
Set `Jwt:Key` via .NET user secrets (recommended for local development) or an environment variable (`Jwt__Key`). Note that `appsettings.Development.json` already provides a dev-only fallback key so `dotnet run` works out of the box in `Development` mode, while non-Development environments require setting the secret explicitly:

```bash
dotnet user-secrets init --project src/OrderSystem.Api
dotnet user-secrets set "Jwt:Key" "replace-with-a-random-string-of-at-least-32-characters" --project src/OrderSystem.Api
```

### 2. Run the API
```bash
dotnet restore
dotnet build
dotnet run --project src/OrderSystem.Api
```

On startup, the SQLite database (`ordersystem.db`) is automatically created and seeded with the default users.

### 3. Run the Tests
```bash
dotnet test
```

## Seeded Credentials

| Role | Email | Password |
| --- | --- | --- |
| Admin | `admin@example.com` | `Admin@123` |
| Customer | `customer@example.com` | `Customer@123` |

## API Endpoints

| Method | Route | Access | Description |
| --- | --- | --- | --- |
| `POST` | `/auth/login` | Public | Authenticate with email/password and receive a JWT |
| `GET` | `/products` | Authenticated | List all products |
| `POST` | `/products` | Admin | Create a new product |
| `PUT` | `/products/{id}` | Admin | Update an existing product |
| `POST` | `/orders` | Customer | Place an order (all-or-nothing stock check, reduces stock, snapshots unit price) |
| `GET` | `/orders/{id}` | Owner or Admin | Get order details |
| `GET` | `/orders` | Customer | List current customer's orders (`page`, `pageSize`, optional `status` filter) |
| `POST` | `/orders/{id}/cancel` | Owner or Admin | Cancel a `Pending` or `Confirmed` order and restore stock |
| `PUT` | `/orders/{id}/status` | Admin | Advance order status (`Pending` → `Confirmed` → `Shipped` → `Delivered`) |

## Error Handling

All unhandled and domain exceptions are caught by `ExceptionHandlingMiddleware` and returned in a consistent JSON structure:

```json
{
  "status": 409,
  "title": "Conflict",
  "detail": "Insufficient stock for product 'Mouse'. Available: 2, requested: 10.",
  "traceId": "..."
}
```

## Assumptions & Design Decisions

1. **Duplicate Product Lines in One Order**: If a customer includes the same `productId` multiple times in a single `POST /orders` request, quantities are summed per product before checking and deducting stock.
2. **Database Creation**: `EnsureCreatedAsync()` is used on startup so the SQLite database initializes automatically without requiring `dotnet-ef` CLI tools.
3. **Password Hashing**: Uses ASP.NET Core Identity's `PasswordHasher<User>` (PBKDF2 with random salt) rather than plain text or custom hashing.
4. **Pagination Defaults**: `GET /orders` defaults to `page=1` and `pageSize=10` (clamped between `1` and `100`), ordered newest-first.
5. **Bonus Feature**: Added an optional `status` query parameter on `GET /orders` to filter orders by status.

## What I Would Improve With More Time

- **Optimistic Concurrency Control**: Add a concurrency token / `RowVersion` on `Product` and `Order` to protect stock updates under high concurrent load.
- **EF Core Migrations**: Switch from `EnsureCreatedAsync()` to explicit EF Core migrations for production schema evolution.
- **Integration Tests**: Add `WebApplicationFactory<Program>` end-to-end HTTP tests covering JWT auth, role authorization (`401`/`403`), and controller routing.
- **OpenAPI / Swagger**: Add Swagger/Swashbuckle with JWT bearer support for interactive API exploration.
- **Refresh Tokens & Rate Limiting**: Add refresh token rotation and rate limiting on `/auth/login`.
