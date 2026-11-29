# OrderSystem — Developer Guide & Code Walkthrough

This document explains everything a developer needs to **set up, run, test, and understand** the `OrderSystem` codebase from end to end.

---

## 1. Project Overview & Tech Stack

`OrderSystem` is a RESTful order management API built with:

- **Runtime / Framework**: .NET 8 (`net8.0`), ASP.NET Core Web API (Controllers)
- **Database & ORM**: Entity Framework Core 8 with **SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`)
- **Authentication & Authorization**: JWT Bearer Tokens (`Microsoft.AspNetCore.Authentication.JwtBearer`) with Role-Based Access Control (`Admin`, `Customer`)
- **Password Hashing**: ASP.NET Core Identity `IPasswordHasher<User>` (PBKDF2 with per-user salt)
- **API Documentation**: Swagger / OpenAPI via `Swashbuckle.AspNetCore` (`6.6.2`) in Development
- **Testing**: `xUnit` with in-memory SQLite (`Microsoft.Data.Sqlite`)

---

## 2. Prerequisites & How to Run

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`8.0.x`)
- Any IDE (Visual Studio 2022, VS Code with C# Dev Kit, or JetBrains Rider) or terminal

### Step-by-Step Setup & Run

1. **Restore and build** (from the solution root containing `OrderSystem.sln`):
   ```bash
   dotnet restore
   dotnet build
   ```

2. **JWT Signing Key Configuration**:
   - In `Development` mode, `src/OrderSystem.Api/appsettings.Development.json` provides a dev-only fallback key (`Jwt:Key`) so the app runs immediately out of the box.
   - For non-Development environments (or to override locally), configure `Jwt:Key` using .NET User Secrets or an environment variable:
     ```bash
     dotnet user-secrets init --project src/OrderSystem.Api
     dotnet user-secrets set "Jwt:Key" "replace-with-a-random-string-of-at-least-32-characters" --project src/OrderSystem.Api
     ```
     Or via environment variable:
     ```powershell
     $env:Jwt__Key = "replace-with-a-random-string-of-at-least-32-characters"
     ```

3. **Run the API**:
   ```bash
   dotnet run --project src/OrderSystem.Api
   ```
   - Default URLs (configured in `src/OrderSystem.Api/Properties/launchSettings.json`):
     - `http://localhost:57950`
     - `https://localhost:57949`
   - In `Development`, opening `http://localhost:57950/` redirects to **`http://localhost:57950/swagger`**.
   - On startup, `ordersystem.db` is created automatically and seeded with two default users.

4. **Run Unit Tests**:
   ```bash
   dotnet test
   ```
   The tests use an isolated in-memory SQLite connection per test, so they do not touch `ordersystem.db` and do not require the API server to be running.

### Seeded Users

| Role | Email | Password |
| --- | --- | --- |
| `Admin` | `admin@example.com` | `Admin@123` |
| `Customer` | `customer@example.com` | `Customer@123` |

---

## 3. Solution Structure

```text
OrderSystem/
├── OrderSystem.sln
├── README.md
├── PROJECT_REQUIREMENTS.md
├── src/OrderSystem.Api/
│   ├── Program.cs                              # App startup, DI, JWT, Swagger, DB init
│   ├── appsettings.json                        # Base config (ConnectionStrings, Jwt issuer/audience)
│   ├── appsettings.Development.json            # Dev-only Jwt:Key fallback
│   ├── Properties/launchSettings.json          # Local HTTP/HTTPS ports & ASPNETCORE_ENVIRONMENT
│   ├── Domain/
│   │   ├── Entities.cs                         # Enums & EF Core entity models
│   │   └── Exceptions.cs                       # Domain/HTTP exception hierarchy
│   ├── Data/
│   │   └── AppDbContext.cs                     # EF Core DbContext, schema rules, DbSeeder
│   ├── Dtos/
│   │   ├── AuthDtos.cs                         # Login request/response records
│   │   ├── ProductDtos.cs                      # Product create/update/response records
│   │   └── OrderDtos.cs                        # Order create/item/paged response records
│   ├── Middleware/
│   │   └── ExceptionHandlingMiddleware.cs      # Global error handler -> consistent JSON
│   ├── Services/
│   │   ├── AuthService.cs                      # Credential check & JWT generation
│   │   ├── ProductService.cs                   # Product CRUD business logic
│   │   └── OrderService.cs                     # Transactional order placement, status, cancel
│   └── Controllers/
│       ├── AuthController.cs                   # POST /auth/login
│       ├── ProductsController.cs               # GET/POST/PUT /products
│       └── OrdersController.cs                 # POST/GET /orders, cancel, status advance
└── tests/OrderSystem.Tests/
    └── OrderServiceTests.cs                    # 8 xUnit tests using SQLite :memory:
```

---

## 4. Request & Middleware Pipeline

Every HTTP request flows through the ASP.NET Core pipeline configured in `Program.cs` in this exact order:

```mermaid
flowchart LR
    Client --> Ex["ExceptionHandlingMiddleware"]
    Ex --> AuthN["UseAuthentication (JWT)"]
    AuthN --> AuthZ["UseAuthorization (Roles)"]
    AuthZ --> Ctrl["Controllers (Model Validation)"]
    Ctrl --> Svc["Services (Business Rules)"]
    Svc --> Db["AppDbContext (SQLite)"]
```

1. **`ExceptionHandlingMiddleware`** wraps the entire pipeline so any exception thrown in authentication, controllers, or services is caught and serialized into one consistent JSON format.
2. **`UseAuthentication`** validates the `Authorization: Bearer <token>` header against `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience`, and token expiry.
3. **`UseAuthorization`** enforces `[Authorize]` and `[Authorize(Roles = "...")]` attributes on controllers/actions.
4. **Controllers** bind & validate request DTOs, extract user claims (`NameIdentifier` / `Role`), and delegate all business logic to services.
5. **Services** enforce business rules, manage database transactions, and throw typed `AppException` subclasses on rule violations.

---

## 5. File-by-File Code Explanation

### 5.1 `src/OrderSystem.Api/Program.cs`
- **Database Registration**: Reads `ConnectionStrings:Default` (defaults to `"Data Source=ordersystem.db"`) and registers `AppDbContext` with `UseSqlite`.
- **Dependency Injection**:
  - `IPasswordHasher<User>` -> `PasswordHasher<User>`
  - `IAuthService` -> `AuthService`
  - `IProductService` -> `ProductService`
  - `IOrderService` -> `OrderService`
- **JWT Configuration**: Reads `Jwt:Key`, `Jwt:Issuer`, and `Jwt:Audience` from `IConfiguration`. Throws `InvalidOperationException` at startup if `Jwt:Key` is missing. Configures `TokenValidationParameters` with `ClockSkew = TimeSpan.FromSeconds(30)`.
- **JSON & Validation Behavior**:
  - Adds `JsonStringEnumConverter` so enums serialize/deserialize as readable strings (e.g. `"Pending"` instead of `0`).
  - Overrides `InvalidModelStateResponseFactory` so `400 Bad Request` model-validation errors match the same `{ status, title, detail, traceId }` shape as `ExceptionHandlingMiddleware`.
- **Swagger UI**: Registers `AddSwaggerGen` with a `Bearer` JWT security definition so developers can click **Authorize** in Swagger UI and test protected endpoints.
- **Startup DB Initialization**: Creates a DI scope, calls `db.Database.EnsureCreatedAsync()`, and runs `DbSeeder.SeedAsync(db, hasher)`.
- **Root Redirect**: In `Development`, `GET /` redirects to `/swagger`.
- **`public partial class Program { }`**: Exposed at the bottom so `WebApplicationFactory<Program>` integration tests can reference it if added later.

---

### 5.2 `src/OrderSystem.Api/Domain/Entities.cs`
Defines the core data model and enums:

- **`UserRole`**: `Customer = 0`, `Admin = 1`
- **`OrderStatus`**: `Pending = 0`, `Confirmed = 1`, `Shipped = 2`, `Delivered = 3`, `Cancelled = 4`
- **`User`**: `Id`, `Email`, `PasswordHash`, `Role`, and navigation `Orders`.
- **`Product`**: `Id`, `Name`, `Price`, `StockQuantity`.
- **`Order`**: `Id`, `UserId`, `User`, `CreatedDate` (UTC), `Status`, `TotalAmount`, and `Items`.
- **`OrderItem`**: `Id`, `OrderId`, `Order`, `ProductId`, `Product`, `Quantity`, `UnitPrice`.
  - **Why `UnitPrice` is stored on `OrderItem`**: It snapshots the product's price at the moment of purchase so future product price edits do not alter historical orders.

---

### 5.3 `src/OrderSystem.Api/Domain/Exceptions.cs`
Defines an abstract `AppException` base class with `StatusCode` and `Title` properties, plus 5 concrete HTTP-mapped exceptions:

| Exception Class | HTTP Status | When Used |
| --- | --- | --- |
| `BadRequestException` | `400 Bad Request` | Empty order items, invalid quantities, blank product name |
| `UnauthorizedException` | `401 Unauthorized` | Wrong login email/password, missing/invalid user ID claim |
| `ForbiddenException` | `403 Forbidden` | A Customer trying to view or cancel another Customer's order |
| `NotFoundException` | `404 Not Found` | Product ID or Order ID does not exist |
| `ConflictException` | `409 Conflict` | Insufficient stock, invalid status transition, cancelling a `Shipped`/`Delivered`/`Cancelled` order |

---

### 5.4 `src/OrderSystem.Api/Data/AppDbContext.cs`
- **Entity Configuration (`OnModelCreating`)**:
  - `User.Email`: required, max length 256, unique index (`IX_Users_Email`).
  - `User.Role` & `Order.Status`: stored as strings via `HasConversion<string>()` for readability in SQLite.
  - `Product.Price`, `Order.TotalAmount`, `OrderItem.UnitPrice`: `HasPrecision(18, 2)`.
  - Relationships:
    - `Order -> User`: `DeleteBehavior.Restrict` (prevents deleting users with orders).
    - `OrderItem -> Order`: `DeleteBehavior.Cascade` (order items belong to the order).
    - `OrderItem -> Product`: `DeleteBehavior.Restrict` (prevents deleting products referenced by orders).
- **`DbSeeder.SeedAsync`**:
  - Checks `if (await db.Users.AnyAsync(ct)) return;` so seeding is idempotent.
  - Hashes `"Admin@123"` and `"Customer@123"` using `IPasswordHasher<User>` and inserts `admin@example.com` and `customer@example.com`.

---

### 5.5 `src/OrderSystem.Api/Dtos/`
Uses immutable C# `record` types with DataAnnotations validation:

- **`AuthDtos.cs`**:
  - `LoginRequest(Email, Password)`: `[Required, EmailAddress]` and `[Required]`.
  - `LoginResponse(Token, ExpiresAt, Email, Role)`.
- **`ProductDtos.cs`**:
  - `CreateProductRequest(Name, Price, StockQuantity)` & `UpdateProductRequest(Name, Price, StockQuantity)`: `Name` length `1..200`, `Price` range `0.01..1,000,000,000`, `StockQuantity >= 0`.
  - `ProductResponse(Id, Name, Price, StockQuantity)`.
- **`OrderDtos.cs`**:
  - `CreateOrderItemRequest(ProductId, Quantity)`: both `>= 1`.
  - `CreateOrderRequest(Items)`: `[Required, MinLength(1)]`.
  - `OrderItemResponse(ProductId, ProductName, Quantity, UnitPrice, LineTotal)`.
  - `OrderResponse(Id, UserId, CreatedDate, Status, TotalAmount, Items)`.
  - `PagedResult<T>(Items, Page, PageSize, TotalCount, TotalPages)`.

---

### 5.6 `src/OrderSystem.Api/Middleware/ExceptionHandlingMiddleware.cs`
Catches all exceptions from downstream middleware/controllers and returns a uniform JSON body:

```json
{
  "status": 409,
  "title": "Conflict",
  "detail": "Insufficient stock for product 'Mouse'. Available: 2, requested: 10.",
  "traceId": "0HN..."
}
```

- `AppException` -> uses its `StatusCode`, `Title`, and `Message`.
- `DbUpdateConcurrencyException` -> `409 Conflict`.
- Any other `Exception` -> `500 Internal Server Error` (shows `exception.Message` only in `Development`, otherwise `"An unexpected error occurred."` so internal details are never leaked).

---

### 5.7 `src/OrderSystem.Api/Services/AuthService.cs`
- **`LoginAsync`**:
  1. Normalizes email (`Trim().ToLowerInvariant()`) and queries `db.Users`.
  2. Verifies password against `user.PasswordHash` with `IPasswordHasher<User>.VerifyHashedPassword`. Throws `UnauthorizedException` if user not found or password fails.
  3. Builds a `JwtSecurityToken` signed with `HmacSha256` using `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience`, and `Jwt:ExpiryMinutes` (default `60`).
  4. Embeds claims: `ClaimTypes.NameIdentifier`, `JwtRegisteredClaimNames.Sub`, `ClaimTypes.Email`, and `ClaimTypes.Role`.

---

### 5.8 `src/OrderSystem.Api/Services/ProductService.cs`
- **`GetAllAsync`**: Uses `AsNoTracking()`, orders by `Id`, and projects directly to `ProductResponse`.
- **`CreateAsync`**: Trims `Name`, validates non-whitespace, inserts `Product`, returns `ProductResponse`.
- **`UpdateAsync`**: Finds `Product` by `Id` (or throws `NotFoundException`), updates `Name`, `Price`, `StockQuantity`, saves changes.

---

### 5.9 `src/OrderSystem.Api/Services/OrderService.cs`
Implements all core order business rules:

- **`PlaceOrderAsync(userId, request)`**:
  1. Validates `Items` is non-empty and all `ProductId` / `Quantity` values are `> 0`.
  2. Groups duplicate `ProductId` entries in the same request by summing their `Quantity` so stock is checked accurately for the total requested amount.
  3. Opens an explicit database transaction (`BeginTransactionAsync`).
  4. Loads all requested products; throws `NotFoundException` if any ID is missing.
  5. Checks `product.StockQuantity < quantity` for **all** items before mutating anything; throws `ConflictException` if any item lacks stock (transaction rolls back on dispose, saving nothing).
  6. Deducts `StockQuantity`, creates `OrderItem`s with `UnitPrice = product.Price` (price snapshot), sets `Status = OrderStatus.Pending`, `CreatedDate = DateTime.UtcNow`, calculates `TotalAmount`, saves, and commits.

- **`GetOrderByIdAsync(orderId, requestingUserId, isAdmin)`**:
  - Loads order with `Items` and `Product`. Throws `NotFoundException` if missing, or `ForbiddenException` if `!isAdmin && order.UserId != requestingUserId`.

- **`GetMyOrdersAsync(userId, page, pageSize, status)`**:
  - Clamps `page >= 1` and `pageSize` to `1..100`.
  - Filters by `UserId == userId` (and optional `Status == status`).
  - Orders newest-first (`CreatedDate` desc, `Id` desc) and returns `PagedResult<OrderResponse>`.

- **`CancelOrderAsync(orderId, requestingUserId, isAdmin)`**:
  - Runs inside a transaction.
  - Enforces existence (`404`) and owner/Admin permission (`403`).
  - Allows cancellation **only** when `Status` is `Pending` or `Confirmed`; otherwise throws `ConflictException`.
  - Restores `item.Product.StockQuantity += item.Quantity` for each item and sets `Status = OrderStatus.Cancelled`.

- **`AdvanceStatusAsync(orderId)`**:
  - Enforces strict one-way progression:
    `Pending -> Confirmed -> Shipped -> Delivered`
  - Throws `ConflictException` if already `Delivered` or `Cancelled`.

---

### 5.10 Controllers (`src/OrderSystem.Api/Controllers/`)
- **`AuthController`** (`/auth`):
  - `POST /auth/login` (`[AllowAnonymous]`) -> `200 OK`
- **`ProductsController`** (`/products`, `[Authorize]`):
  - `GET /products` (any authenticated user) -> `200 OK`
  - `POST /products` (`Admin`) -> `201 Created`
  - `PUT /products/{id}` (`Admin`) -> `200 OK`
- **`OrdersController`** (`/orders`, `[Authorize]`):
  - `POST /orders` (`Customer`) -> `201 Created`
  - `GET /orders/{id}` (`Owner` or `Admin`) -> `200 OK`
  - `GET /orders` (`Customer`, query params `page`, `pageSize`, `status`) -> `200 OK`
  - `POST /orders/{id}/cancel` (`Owner` or `Admin`) -> `200 OK`
  - `PUT /orders/{id}/status` (`Admin`) -> `200 OK`

---

### 5.11 `tests/OrderSystem.Tests/OrderServiceTests.cs`
Uses `SqliteConnection("DataSource=:memory:")` kept open for the lifetime of each test class instance (`IDisposable`) so EF Core transactions and foreign keys behave identically to production SQLite.

**8 Unit Tests Included**:
1. `PlaceOrder_SufficientStock_ReducesStockAndSnapshotsPrice` — verifies stock deduction, `TotalAmount`, and that later product price changes do not affect existing `OrderItem.UnitPrice`.
2. `PlaceOrder_InsufficientStock_FailsAndSavesNothing` — verifies all-or-nothing rollback when one item succeeds and a second item exceeds stock.
3. `PlaceOrder_ProductNotFound_ThrowsNotFoundException` — verifies `404` behavior for unknown product IDs.
4. `AdvanceStatus_ValidFlow_ProgressesToDeliveredAndRejectsFurtherAdvance` — verifies `Pending -> Confirmed -> Shipped -> Delivered` and `409` after `Delivered`.
5. `CancelOrder_WhenPendingOrConfirmed_RestoresStock` — verifies stock restoration and that cancelled orders cannot be advanced or cancelled again.
6. `CancelOrder_WhenShipped_ThrowsConflictException` — verifies `Shipped` orders cannot be cancelled.
7. `GetOrCancelOrder_ByDifferentCustomer_ThrowsForbiddenException` — verifies `403` for other customers and allows `Admin` access.
8. `GetMyOrders_ReturnsOnlyCustomersOrdersPaginated` — verifies customer isolation and pagination metadata (`TotalCount`, `TotalPages`, `Items`).

---

## 6. Common Troubleshooting

| Issue | Cause | Fix |
| --- | --- | --- |
| `Jwt:Key configuration is missing` | Running outside `Development` without setting `Jwt:Key` | Set `Jwt__Key` env var or run `dotnet user-secrets set "Jwt:Key" "..." --project src/OrderSystem.Api` |
| `401 Unauthorized` on `/products` or `/orders` | Missing or expired JWT | Call `POST /auth/login` and pass `Authorization: Bearer <token>` |
| Need a fresh database | Existing `ordersystem.db` has old test data | Stop the API, delete `ordersystem.db`, and run `dotnet run` again |
| HTTPS certificate warning in browser | Local dev cert not trusted | Use `http://localhost:57950/swagger` or run `dotnet dev-certs https --trust` |

