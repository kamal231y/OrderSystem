namespace OrderSystem.Api.Domain;

/// <summary>
/// Defines the authorization roles available in the system.
/// </summary>
public enum UserRole
{
    Customer = 0,
    Admin = 1
}

/// <summary>
/// Represents the lifecycle states of an order.
/// Normal flow is strictly one-way: Pending -> Confirmed -> Shipped -> Delivered.
/// Orders can only move to Cancelled from Pending or Confirmed.
/// </summary>
public enum OrderStatus
{
    Pending = 0,
    Confirmed = 1,
    Shipped = 2,
    Delivered = 3,
    Cancelled = 4
}

/// <summary>
/// Represents an application user (Admin or Customer) stored in the database.
/// </summary>
public class User
{
    public int Id { get; set; }

    // Stored normalized/unique; used as the login identifier.
    public string Email { get; set; } = string.Empty;

    // Salted PBKDF2 hash produced by IPasswordHasher<User> (never plain text).
    public string PasswordHash { get; set; } = string.Empty;

    public UserRole Role { get; set; }

    // Navigation property for all orders placed by this user.
    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

/// <summary>
/// Represents a purchasable product with current price and available inventory.
/// </summary>
public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
}

/// <summary>
/// Represents a customer order containing one or more line items.
/// </summary>
public class Order
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }

    // Stored in UTC when the order is placed.
    public DateTime CreatedDate { get; set; }

    public OrderStatus Status { get; set; }

    // Sum of (Quantity * UnitPrice) across all items in this order.
    public decimal TotalAmount { get; set; }

    public List<OrderItem> Items { get; set; } = new();
}

/// <summary>
/// Represents a single product line within an order.
/// </summary>
public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order? Order { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }

    // Snapshot of Product.Price at purchase time so future price changes don't alter past orders.
    public decimal UnitPrice { get; set; }
}
