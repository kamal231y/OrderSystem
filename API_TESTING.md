# OrderSystem — API Documentation & Testing Guide

Base URL (local Development):
- **HTTP**: `http://localhost:57950`
- **HTTPS**: `https://localhost:57949`
- **Swagger UI**: `http://localhost:57950/swagger`

> All protected endpoints require the header:
> `Authorization: Bearer <your_jwt_token>`

---

## 1. Seeded Test Accounts

| Role | Email | Password |
| --- | --- | --- |
| `Admin` | `admin@example.com` | `Admin@123` |
| `Customer` | `customer@example.com` | `Customer@123` |

---

## 2. Testing via Swagger UI (Easiest)

1. Start the API (`dotnet run --project src/OrderSystem.Api`).
2. Open `http://localhost:57950/swagger` in your browser.
3. Expand **`POST /auth/login`** -> **Try it out** -> send Admin or Customer credentials.
4. Copy the `token` string from the `200` response.
5. Click **Authorize** at the top right, paste the token (without `Bearer ` prefix), and click **Authorize**.
6. Test any endpoint directly from Swagger UI.

---

## 3. Endpoint Reference & Test Cases

### 3.1 Authentication

#### `POST /auth/login` (Public)
Returns a JWT token valid for `60` minutes (`Jwt:ExpiryMinutes` in `appsettings.json`).

- **Request**:
  ```json
  {
    "email": "customer@example.com",
    "password": "Customer@123"
  }
  ```
- **Response (`200 OK`)**:
  ```json
  {
    "token": "eyJhbGciOiJIUzI1NiIs...",
    "expiresAt": "2026-11-28T13:30:00Z",
    "email": "customer@example.com",
    "role": "Customer"
  }
  ```
- **Error Cases**:
  - `400 Bad Request`: invalid email format or missing password
  - `401 Unauthorized`: wrong email or password

**curl**:
```bash
curl -X POST http://localhost:57950/auth/login \
  -H "Content-Type: application/json" \
  -d "{\"email\":\"admin@example.com\",\"password\":\"Admin@123\"}"
```

---

### 3.2 Products

#### `GET /products` (Any Authenticated User)
Lists all products ordered by `Id`.

- **Response (`200 OK`)**:
  ```json
  [
    {
      "id": 1,
      "name": "Mechanical Keyboard",
      "price": 75.50,
      "stockQuantity": 10
    }
  ]
  ```
- **Error Cases**: `401 Unauthorized` (no/invalid token)

#### `POST /products` (Admin Only)
Creates a new product.

- **Request**:
  ```json
  {
    "name": "Mechanical Keyboard",
    "price": 75.50,
    "stockQuantity": 10
  }
  ```
- **Response (`201 Created`)**: Returns created `ProductResponse` with `Location: /products/{id}`.
- **Error Cases**:
  - `400 Bad Request`: empty name, `price <= 0`, or `stockQuantity < 0`
  - `401 Unauthorized`: missing token
  - `403 Forbidden`: called with a `Customer` token

#### `PUT /products/{id}` (Admin Only)
Updates an existing product's `name`, `price`, and `stockQuantity`.

- **Request**:
  ```json
  {
    "name": "Mechanical Keyboard Pro",
    "price": 89.99,
    "stockQuantity": 25
  }
  ```
- **Response (`200 OK`)**: Updated `ProductResponse`.
- **Error Cases**: `400 Bad Request`, `403 Forbidden` (Customer), `404 Not Found` (unknown `id`)

---

### 3.3 Orders

#### `POST /orders` (Customer Only)
Places an order with one or more products.
- Validates stock for **all** items atomically (if any item has insufficient stock, nothing is saved).
- Reduces product `stockQuantity` and snapshots `unitPrice` at purchase time.
- Duplicate `productId` lines in the same request are combined before checking stock.

- **Request**:
  ```json
  {
    "items": [
      { "productId": 1, "quantity": 2 }
    ]
  }
  ```
- **Response (`201 Created`)**:
  ```json
  {
    "id": 1,
    "userId": 2,
    "createdDate": "2026-11-28T12:40:00Z",
    "status": "Pending",
    "totalAmount": 151.00,
    "items": [
      {
        "productId": 1,
        "productName": "Mechanical Keyboard",
        "quantity": 2,
        "unitPrice": 75.50,
        "lineTotal": 151.00
      }
    ]
  }
  ```
- **Error Cases**:
  - `400 Bad Request`: empty `items` or `quantity <= 0`
  - `403 Forbidden`: called with an `Admin` token
  - `404 Not Found`: `productId` does not exist
  - `409 Conflict`: insufficient stock

#### `GET /orders` (Customer Only)
Lists the logged-in customer's own orders, newest first, with pagination and an optional `status` filter.

- **Query Parameters**:
  - `page` (optional, default `1`, minimum `1`)
  - `pageSize` (optional, default `10`, clamped `1..100`)
  - `status` (optional: `Pending`, `Confirmed`, `Shipped`, `Delivered`, `Cancelled`)
- **Example**: `GET /orders?page=1&pageSize=10&status=Pending`
- **Response (`200 OK`)**:
  ```json
  {
    "items": [ ... ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1
  }
  ```

#### `GET /orders/{id}` (Order Owner or Admin)
Gets a single order's details.
- **Response (`200 OK`)**: `OrderResponse`
- **Error Cases**: `403 Forbidden` (another Customer's order), `404 Not Found`

#### `PUT /orders/{id}/status` (Admin Only)
Advances an order one step forward:
`Pending` -> `Confirmed` -> `Shipped` -> `Delivered`

- **Response (`200 OK`)**: Updated `OrderResponse`
- **Error Cases**:
  - `403 Forbidden` (Customer token)
  - `404 Not Found`
  - `409 Conflict` (order is already `Delivered` or `Cancelled`)

#### `POST /orders/{id}/cancel` (Order Owner or Admin)
Cancels an order **only** while its status is `Pending` or `Confirmed`, and restores `stockQuantity` for all items.

- **Response (`200 OK`)**: Updated `OrderResponse` with `"status": "Cancelled"`
- **Error Cases**:
  - `403 Forbidden` (another Customer's order)
  - `404 Not Found`
  - `409 Conflict` (order is `Shipped`, `Delivered`, or already `Cancelled`)

---

## 4. Consistent Error Response Format

All error responses (`400`, `401`, `403`, `404`, `409`, `500`) returned by `ExceptionHandlingMiddleware` and model validation follow this structure:

```json
{
  "status": 409,
  "title": "Conflict",
  "detail": "Insufficient stock for product 'Mechanical Keyboard'. Available: 1, requested: 5.",
  "traceId": "0HN..."
}
```

---

## 5. End-to-End PowerShell Test Script

Run this in PowerShell while the API is running on `http://localhost:57950` to test the full Admin + Customer workflow:

```powershell
$base = "http://localhost:57950"

# 1. Admin login & create product
$admin = Invoke-RestMethod -Method Post -Uri "$base/auth/login" -ContentType "application/json" `
  -Body '{"email":"admin@example.com","password":"Admin@123"}'
$adminHeaders = @{ Authorization = "Bearer $($admin.token)" }

$product = Invoke-RestMethod -Method Post -Uri "$base/products" -Headers $adminHeaders -ContentType "application/json" `
  -Body '{"name":"USB-C Hub","price":45.00,"stockQuantity":5}'
$product

# 2. Customer login, list products, place order
$cust = Invoke-RestMethod -Method Post -Uri "$base/auth/login" -ContentType "application/json" `
  -Body '{"email":"customer@example.com","password":"Customer@123"}'
$custHeaders = @{ Authorization = "Bearer $($cust.token)" }

Invoke-RestMethod -Method Get -Uri "$base/products" -Headers $custHeaders

$order = Invoke-RestMethod -Method Post -Uri "$base/orders" -Headers $custHeaders -ContentType "application/json" `
  -Body "{`"items`":[{`"productId`":$($product.id),`"quantity`":2}]}"
$order

# 3. Admin advances status: Pending -> Confirmed
Invoke-RestMethod -Method Put -Uri "$base/orders/$($order.id)/status" -Headers $adminHeaders

# 4. Customer lists orders & cancels order (stock restored back to 5)
Invoke-RestMethod -Method Get -Uri "$base/orders?page=1&pageSize=10" -Headers $custHeaders
Invoke-RestMethod -Method Post -Uri "$base/orders/$($order.id)/cancel" -Headers $custHeaders
Invoke-RestMethod -Method Get -Uri "$base/products" -Headers $custHeaders
```

