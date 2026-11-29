# OrderSystem — Start-to-End Codebase Walkthrough (Folder & `.cs` File Guide)

This document walks through **every folder and every `.cs` file** in the project from start to end—explaining **what** each file does, **how** the pieces connect, and **why** each design decision was made.

---

## 1. How the Project Was Built (Start to End)

The project follows a clean **Layered Architecture** inside a single Web API project (`OrderSystem.Api`) plus a dedicated test project (`OrderSystem.Tests`):

1. **Step 1 — Domain (`Domain/`)**: Defined the core entities (`User`, `Product`, `Order`, `OrderItem`), enums (`UserRole`, `OrderStatus`), and HTTP-mapped domain exceptions (`AppException` subclasses).
2. **Step 2 — Data Access (`Data/`)**: Configured EF Core with SQLite in `AppDbContext`, set up relationships/constraints, and added `DbSeeder` to seed the Admin and Customer accounts with hashed passwords.
3. **Step 3 — API Contracts (`Dtos/`)**: Created separate Request/Response `record` types with DataAnnotations validation so database entities are never exposed directly over HTTP.
4. **Step 4 — Error Handling (`Middleware/`)**: Built `ExceptionHandlingMiddleware` so every exception becomes one consistent JSON shape (`status`, `title`, `detail`, `traceId`).
5. **Step 5 — Business Logic (`Services/`)**: Implemented `AuthService`, `ProductService`, and `OrderService` where all business rules (JWT generation, transactional stock checks, price snapshots, status workflow, ownership checks) live.
6. **Step 6 — HTTP Endpoints (`Controllers/`)**: Built thin controllers (`AuthController`, `ProductsController`, `OrdersController`) that handle routing, `[Authorize]` / role attributes, and delegate to services.
7. **Step 7 — App Wiring (`Program.cs`)**: Connected DI, SQLite, JWT Bearer auth, consistent `400` validation responses, Swagger UI, and automatic DB creation + seeding on startup.
8. **Step 8 — Unit Tests (`tests/OrderSystem.Tests/`)**: Wrote 8 `xUnit` tests in `OrderServiceTests.cs` against real SQLite in-memory (`DataSource=:memory:`) to verify all order business rules.

---

## 2. Folder-by-Folder & `.cs` File Explanation

### Folder: `src/OrderSystem.Api/` (Root)

#### `Program.cs`
- **Purpose**: Application entry point and composition root.
- **What it does**:
  - Registers `AppDbContext` with SQLite (`ConnectionStrings:Default`, fallback `"Data Source=ordersystem.db"`).
  - Registers services in DI (`IPasswordHasher<User>`, `IAuthService`, `IProductService`, `IOrderService`).
  - Configures JWT Bearer authentication (`ValidateIssuer`, `ValidateAudience`, `ValidateLifetime`, `ValidateIssuerSigningKey`, `ClockSkew = 30s`) using `Jwt:Key`.
  - Configures `JsonStringEnumConverter` so enums like `OrderStatus` serialize as `"Pending"` instead of numbers.
  - Overrides `InvalidModelStateResponseFactory` so `400` validation errors match the exact `{ status, title, detail, traceId }` format of `ExceptionHandlingMiddleware`.
  - Configures Swagger/OpenAPI with a `Bearer` JWT security scheme (and redirects `/` -> `/swagger` in `Development`).
  - Runs `EnsureCreatedAsync()` and `DbSeeder.SeedAsync()` at startup so the database is ready on first run.
  - Exposes `public partial class Program { }` for integration testing.
- **Why**: Keeps startup configuration in one place and guarantees the DB + seed users exist before the first request arrives.

---

### Folder: `src/OrderSystem.Api/Domain/`
Contains pure domain models and domain exceptions with no HTTP controller or EF Core query logic.

#### `Domain/Entities.cs`
- **Purpose**: Defines the database entities and domain enums.
- **What's inside**:
  - `UserRole` (`Customer`, `Admin`) and `OrderStatus` (`Pending`, `Confirmed`, `Shipped`, `Delivered`, `Cancelled`).
  - `User`: `Id`, `Email`, `PasswordHash`, `Role`, `Orders`.
  - `Product`: `Id`, `Name`, `Price`, `StockQuantity`.
  - `Order`: `Id`, `UserId`, `User`, `CreatedDate` (UTC), `Status`, `TotalAmount`, `Items`.
  - `OrderItem`: `Id`, `OrderId`, `Order`, `ProductId`, `Product`, `Quantity`, `UnitPrice`.
- **Why**: `OrderItem.UnitPrice` stores the product's price **at purchase time** so later price updates on `Product` never corrupt historical order totals.

#### `Domain/Exceptions.cs`
- **Purpose**: Maps business rule failures to clean HTTP status codes without coupling services to `ControllerBase`.
- **What's inside**:
  - Abstract `AppException(string message)` with `StatusCode` and `Title`.
  - `BadRequestException` (`400`) — invalid input/empty order.
  - `UnauthorizedException` (`401`) — bad login credentials or invalid token claim.
  - `ForbiddenException` (`403`) — customer accessing/cancelling another customer's order.
  - `NotFoundException` (`404`) — missing product or order.
  - `ConflictException` (`409`) — insufficient stock, invalid status transition, or cancelling a shipped/delivered order.
- **Why**: Services throw expressive domain exceptions, and `ExceptionHandlingMiddleware` translates them into HTTP responses uniformly.

---

### Folder: `src/OrderSystem.Api/Data/`
Contains EF Core persistence configuration and initial data seeding.

#### `Data/AppDbContext.cs`
- **Purpose**: Defines the EF Core `DbContext` (`Users`, `Products`, `Orders`, `OrderItems`) and `DbSeeder`.
- **What's inside**:
  - `OnModelCreating`:
    - Unique index on `User.Email` (`IX_Users_Email`).
    - String conversion (`HasConversion<string>()`) for `User.Role` and `Order.Status` so SQLite rows are human-readable.
    - `HasPrecision(18, 2)` for `Price`, `TotalAmount`, and `UnitPrice`.
    - Foreign keys: `Order -> User` (`Restrict`), `OrderItem -> Order` (`Cascade`), `OrderItem -> Product` (`Restrict`).
  - `DbSeeder.SeedAsync`:
    - Idempotent (`if (await db.Users.AnyAsync(ct)) return;`).
    - Seeds `admin@example.com` (`Admin@123`) and `customer@example.com` (`Customer@123`) using `IPasswordHasher<User>`.
- **Why**: Centralizes schema constraints and ensures passwords are never stored in plain text.

---

### Folder: `src/OrderSystem.Api/Dtos/`
Contains Data Transfer Objects (DTOs) used as API request/response contracts.

#### `Dtos/AuthDtos.cs`
- **What's inside**: `LoginRequest(Email, Password)` with `[Required, EmailAddress]` / `[Required]`, and `LoginResponse(Token, ExpiresAt, Email, Role)`.
- **Why**: Prevents exposing `User.PasswordHash` and validates login input before reaching `AuthService`.

#### `Dtos/ProductDtos.cs`
- **What's inside**: `CreateProductRequest`, `UpdateProductRequest` (validating `Name` length `1..200`, `Price >= 0.01`, `StockQuantity >= 0`), and `ProductResponse`.
- **Why**: Enforces valid pricing and non-negative stock at the API boundary.

#### `Dtos/OrderDtos.cs`
- **What's inside**: `CreateOrderItemRequest(ProductId, Quantity)`, `CreateOrderRequest(Items)`, `OrderItemResponse`, `OrderResponse`, and `PagedResult<T>(Items, Page, PageSize, TotalCount, TotalPages)`.
- **Why**: Shapes clean nested order responses (including `ProductName` and `LineTotal`) and standardized pagination metadata.

---

### Folder: `src/OrderSystem.Api/Middleware/`
Contains cross-cutting HTTP pipeline components.

#### `Middleware/ExceptionHandlingMiddleware.cs`
- **Purpose**: Global exception handler wrapping every request.
- **What it does**:
  - Catches `AppException` -> maps to its `StatusCode` & `Title`.
  - Catches `DbUpdateConcurrencyException` -> maps to `409 Conflict`.
  - Catches any unexpected `Exception` -> logs error and returns `500 Internal Server Error` (hides raw exception message outside `Development`).
  - Writes `{ status, title, detail, traceId }` JSON.
- **Why**: Avoids repetitive `try/catch` blocks in every controller and guarantees clients always receive a predictable error format.

---

### Folder: `src/OrderSystem.Api/Services/`
Contains all application business logic, isolated from HTTP concerns.

#### `Services/AuthService.cs`
- **Purpose**: Authenticates users and issues signed JWTs (`IAuthService` / `AuthService`).
- **What it does**:
  - Normalizes email, looks up `User`, verifies password hash via `IPasswordHasher<User>`.
  - Generates an HMAC-SHA256 `JwtSecurityToken` with `NameIdentifier`, `Sub`, `Email`, and `Role` claims and configured expiry.
- **Why**: Keeps token creation and password verification out of `AuthController`.

#### `Services/ProductService.cs`
- **Purpose**: Manages products (`IProductService` / `ProductService`).
- **What it does**:
  - `GetAllAsync`: read-only `AsNoTracking()` query ordered by `Id`.
  - `CreateAsync`: trims name, validates non-blank, inserts `Product`.
  - `UpdateAsync`: finds product (or throws `NotFoundException`), updates fields, saves.
- **Why**: Clean separation between HTTP routing and EF Core product operations.

#### `Services/OrderService.cs`
- **Purpose**: Implements all order placement, authorization, cancellation, and status rules (`IOrderService` / `OrderService`).
- **What it does**:
  - `PlaceOrderAsync`: validates non-empty items, combines duplicate `ProductId` lines, opens a DB transaction, verifies all products exist (`404`) and have enough stock (`409`), deducts stock, snapshots `UnitPrice`, computes `TotalAmount`, saves, and commits.
  - `GetOrderByIdAsync`: fetches order with items/products; blocks non-owner Customers with `403 Forbidden`.
  - `GetMyOrdersAsync`: clamps `page >= 1` and `pageSize` `1..100`, filters by `UserId` (and optional `OrderStatus? status`), orders newest-first, returns `PagedResult<OrderResponse>`.
  - `CancelOrderAsync`: runs in a transaction, checks owner/Admin (`403`), allows cancel only in `Pending` or `Confirmed` (`409` otherwise), restores `StockQuantity`, sets `Cancelled`.
  - `AdvanceStatusAsync`: advances `Pending -> Confirmed -> Shipped -> Delivered`; throws `409` if `Delivered` or `Cancelled`.
- **Why**: Using explicit transactions guarantees all-or-nothing stock updates—if the second item in an order fails, nothing is saved.

---

### Folder: `src/OrderSystem.Api/Controllers/`
Thin HTTP adapters that route requests, enforce `[Authorize]` roles, and call services.

#### `Controllers/AuthController.cs`
- **Route**: `/auth`
- **Endpoint**: `POST /auth/login` (`[AllowAnonymous]`) -> calls `IAuthService.LoginAsync`.

#### `Controllers/ProductsController.cs`
- **Route**: `/products` (`[Authorize]`)
- **Endpoints**:
  - `GET /products` (any authenticated user)
  - `POST /products` (`[Authorize(Roles = "Admin")]`) -> returns `201 Created`
  - `PUT /products/{id}` (`[Authorize(Roles = "Admin")]`) -> returns `200 OK`

#### `Controllers/OrdersController.cs`
- **Route**: `/orders` (`[Authorize]`)
- **Endpoints**:
  - `POST /orders` (`Customer`) -> returns `201 Created`
  - `GET /orders/{id}` (any authenticated user; service enforces Owner or Admin)
  - `GET /orders` (`Customer`) -> paginated list with optional `status` filter
  - `POST /orders/{id}/cancel` (any authenticated user; service enforces Owner or Admin)
  - `PUT /orders/{id}/status` (`Admin`)
- **Helper**: Reads `UserId` from `ClaimTypes.NameIdentifier` / `sub` claim and `IsAdmin()` from `User.IsInRole("Admin")`.

---

### Folder: `tests/OrderSystem.Tests/`

#### `OrderServiceTests.cs`
- **Purpose**: Automated unit tests for `OrderService` using `xUnit`.
- **How it works**:
  - Opens a `SqliteConnection("DataSource=:memory:")` per test instance and calls `_db.Database.EnsureCreated()`.
  - Using real SQLite in-memory (instead of EF Core's `UseInMemoryDatabase`) ensures relational foreign keys and `BeginTransactionAsync()` work just like production.
- **8 Tests Covered**:
  1. `PlaceOrder_SufficientStock_ReducesStockAndSnapshotsPrice`
  2. `PlaceOrder_InsufficientStock_FailsAndSavesNothing`
  3. `PlaceOrder_ProductNotFound_ThrowsNotFoundException`
  4. `AdvanceStatus_ValidFlow_ProgressesToDeliveredAndRejectsFurtherAdvance`
  5. `CancelOrder_WhenPendingOrConfirmed_RestoresStock`
  6. `CancelOrder_WhenShipped_ThrowsConflictException`
  7. `GetOrCancelOrder_ByDifferentCustomer_ThrowsForbiddenException`
  8. `GetMyOrders_ReturnsOnlyCustomersOrdersPaginated`

---

## 3. Key Talking Points (For Code Walkthrough / Interview)

- **Why Services + Thin Controllers?** Controllers only handle HTTP/auth attributes; all business rules live in `Services/` so they are easy to unit-test without spinning up an HTTP server.
- **Why `BeginTransactionAsync` in `PlaceOrderAsync` and `CancelOrderAsync`?** Ensures stock deduction/restoration and order state updates succeed or roll back together atomically.
- **Why `UnitPrice` on `OrderItem`?** Product prices change over time; an order must preserve the exact price the customer paid.
- **Why `PasswordHasher<User>`?** Built-in PBKDF2 with random salt—avoids weak custom hashing or plain-text passwords.
- **Why SQLite `:memory:` in Tests?** EF's non-relational InMemory provider ignores transactions and foreign keys; SQLite in-memory tests real SQL constraints and transactions fast with zero disk cleanup.

