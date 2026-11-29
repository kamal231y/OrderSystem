using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OrderSystem.Api.Data;
using OrderSystem.Api.Domain;
using OrderSystem.Api.Dtos;
using OrderSystem.Api.Services;
using Xunit;

namespace OrderSystem.Tests;

/// <summary>
/// Unit tests for OrderService using an isolated SQLite in-memory database per test
/// so real relational constraints and transactions are exercised.
/// </summary>
public class OrderServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly OrderService _service;

    public OrderServiceTests()
    {
        // Keep the :memory: connection open for the lifetime of the test; closing it destroys the DB.
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        _service = new OrderService(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    // Helper to seed two customers and two products for each test scenario.
    private async Task<(User Customer1, User Customer2, Product Laptop, Product Mouse)> SeedDataAsync()
    {
        var customer1 = new User { Email = "c1@example.com", PasswordHash = "hash1", Role = UserRole.Customer };
        var customer2 = new User { Email = "c2@example.com", PasswordHash = "hash2", Role = UserRole.Customer };
        var laptop = new Product { Name = "Laptop", Price = 1000m, StockQuantity = 5 };
        var mouse = new Product { Name = "Mouse", Price = 25m, StockQuantity = 2 };

        _db.Users.AddRange(customer1, customer2);
        _db.Products.AddRange(laptop, mouse);
        await _db.SaveChangesAsync();

        return (customer1, customer2, laptop, mouse);
    }

    [Fact]
    public async Task PlaceOrder_SufficientStock_ReducesStockAndSnapshotsPrice()
    {
        var (customer, _, laptop, mouse) = await SeedDataAsync();

        var order = await _service.PlaceOrderAsync(customer.Id, new CreateOrderRequest(
        [
            new CreateOrderItemRequest(laptop.Id, 2),
            new CreateOrderItemRequest(mouse.Id, 1)
        ]));

        Assert.Equal("Pending", order.Status);
        Assert.Equal(2025m, order.TotalAmount);
        Assert.Equal(2, order.Items.Count);

        // Update product price after order; existing order item must retain purchase-time price.
        laptop.Price = 1200m;
        await _db.SaveChangesAsync();

        var fetched = await _service.GetOrderByIdAsync(order.Id, customer.Id, isAdmin: false);
        Assert.Equal(1000m, fetched.Items.Single(i => i.ProductId == laptop.Id).UnitPrice);

        var updatedLaptop = await _db.Products.FindAsync(laptop.Id);
        var updatedMouse = await _db.Products.FindAsync(mouse.Id);
        Assert.Equal(3, updatedLaptop!.StockQuantity);
        Assert.Equal(1, updatedMouse!.StockQuantity);
    }

    [Fact]
    public async Task PlaceOrder_InsufficientStock_FailsAndSavesNothing()
    {
        var (customer, _, laptop, mouse) = await SeedDataAsync();

        // First item has enough stock (2 <= 5), second item exceeds stock (10 > 2).
        // All-or-nothing rule: the entire order must fail and no stock may change.
        var ex = await Assert.ThrowsAsync<ConflictException>(() =>
            _service.PlaceOrderAsync(customer.Id, new CreateOrderRequest(
            [
                new CreateOrderItemRequest(laptop.Id, 2),
                new CreateOrderItemRequest(mouse.Id, 10)
            ])));

        Assert.Contains("Insufficient stock", ex.Message);
        Assert.Empty(await _db.Orders.ToListAsync());
        Assert.Empty(await _db.OrderItems.ToListAsync());

        // Neither product's stock should have changed.
        Assert.Equal(5, (await _db.Products.AsNoTracking().FirstAsync(p => p.Id == laptop.Id)).StockQuantity);
        Assert.Equal(2, (await _db.Products.AsNoTracking().FirstAsync(p => p.Id == mouse.Id)).StockQuantity);
    }

    [Fact]
    public async Task PlaceOrder_ProductNotFound_ThrowsNotFoundException()
    {
        var (customer, _, _, _) = await SeedDataAsync();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _service.PlaceOrderAsync(customer.Id, new CreateOrderRequest(
            [
                new CreateOrderItemRequest(999, 1)
            ])));
    }

    [Fact]
    public async Task AdvanceStatus_ValidFlow_ProgressesToDeliveredAndRejectsFurtherAdvance()
    {
        var (customer, _, laptop, _) = await SeedDataAsync();
        var order = await _service.PlaceOrderAsync(customer.Id, new CreateOrderRequest(
        [
            new CreateOrderItemRequest(laptop.Id, 1)
        ]));

        var confirmed = await _service.AdvanceStatusAsync(order.Id);
        Assert.Equal("Confirmed", confirmed.Status);

        var shipped = await _service.AdvanceStatusAsync(order.Id);
        Assert.Equal("Shipped", shipped.Status);

        var delivered = await _service.AdvanceStatusAsync(order.Id);
        Assert.Equal("Delivered", delivered.Status);

        // Delivered is a terminal state.
        await Assert.ThrowsAsync<ConflictException>(() => _service.AdvanceStatusAsync(order.Id));
    }

    [Fact]
    public async Task CancelOrder_WhenPendingOrConfirmed_RestoresStock()
    {
        var (customer, _, laptop, _) = await SeedDataAsync();
        var order = await _service.PlaceOrderAsync(customer.Id, new CreateOrderRequest(
        [
            new CreateOrderItemRequest(laptop.Id, 3)
        ]));

        Assert.Equal(2, (await _db.Products.AsNoTracking().FirstAsync(p => p.Id == laptop.Id)).StockQuantity);

        await _service.AdvanceStatusAsync(order.Id); // Pending -> Confirmed
        var cancelled = await _service.CancelOrderAsync(order.Id, customer.Id, isAdmin: false);

        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal(5, (await _db.Products.AsNoTracking().FirstAsync(p => p.Id == laptop.Id)).StockQuantity);

        // Cannot advance or cancel a cancelled order.
        await Assert.ThrowsAsync<ConflictException>(() => _service.AdvanceStatusAsync(order.Id));
        await Assert.ThrowsAsync<ConflictException>(() => _service.CancelOrderAsync(order.Id, customer.Id, isAdmin: false));
    }

    [Fact]
    public async Task CancelOrder_WhenShipped_ThrowsConflictException()
    {
        var (customer, _, laptop, _) = await SeedDataAsync();
        var order = await _service.PlaceOrderAsync(customer.Id, new CreateOrderRequest(
        [
            new CreateOrderItemRequest(laptop.Id, 1)
        ]));

        await _service.AdvanceStatusAsync(order.Id); // Confirmed
        await _service.AdvanceStatusAsync(order.Id); // Shipped

        await Assert.ThrowsAsync<ConflictException>(() =>
            _service.CancelOrderAsync(order.Id, customer.Id, isAdmin: false));
    }

    [Fact]
    public async Task GetOrCancelOrder_ByDifferentCustomer_ThrowsForbiddenException()
    {
        var (customer1, customer2, laptop, _) = await SeedDataAsync();
        var order = await _service.PlaceOrderAsync(customer1.Id, new CreateOrderRequest(
        [
            new CreateOrderItemRequest(laptop.Id, 1)
        ]));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _service.GetOrderByIdAsync(order.Id, customer2.Id, isAdmin: false));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            _service.CancelOrderAsync(order.Id, customer2.Id, isAdmin: false));

        // Admin can view any customer's order.
        var adminView = await _service.GetOrderByIdAsync(order.Id, customer2.Id, isAdmin: true);
        Assert.Equal(order.Id, adminView.Id);
    }

    [Fact]
    public async Task GetMyOrders_ReturnsOnlyCustomersOrdersPaginated()
    {
        var (customer1, customer2, laptop, mouse) = await SeedDataAsync();

        await _service.PlaceOrderAsync(customer1.Id, new CreateOrderRequest([new CreateOrderItemRequest(laptop.Id, 1)]));
        await _service.PlaceOrderAsync(customer1.Id, new CreateOrderRequest([new CreateOrderItemRequest(laptop.Id, 1)]));
        await _service.PlaceOrderAsync(customer1.Id, new CreateOrderRequest([new CreateOrderItemRequest(mouse.Id, 1)]));
        await _service.PlaceOrderAsync(customer2.Id, new CreateOrderRequest([new CreateOrderItemRequest(mouse.Id, 1)]));

        var page1 = await _service.GetMyOrdersAsync(customer1.Id, page: 1, pageSize: 2);
        var page2 = await _service.GetMyOrdersAsync(customer1.Id, page: 2, pageSize: 2);

        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);
        Assert.Single(page2.Items);
        Assert.All(page1.Items.Concat(page2.Items), o => Assert.Equal(customer1.Id, o.UserId));
    }
}
