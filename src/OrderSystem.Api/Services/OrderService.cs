using Microsoft.EntityFrameworkCore;
using OrderSystem.Api.Data;
using OrderSystem.Api.Domain;
using OrderSystem.Api.Dtos;

namespace OrderSystem.Api.Services;

public interface IOrderService
{
    Task<OrderResponse> PlaceOrderAsync(int userId, CreateOrderRequest request, CancellationToken ct = default);
    Task<OrderResponse> GetOrderByIdAsync(int orderId, int requestingUserId, bool isAdmin, CancellationToken ct = default);
    Task<PagedResult<OrderResponse>> GetMyOrdersAsync(int userId, int page = 1, int pageSize = 10, OrderStatus? status = null, CancellationToken ct = default);
    Task<OrderResponse> CancelOrderAsync(int orderId, int requestingUserId, bool isAdmin, CancellationToken ct = default);
    Task<OrderResponse> AdvanceStatusAsync(int orderId, CancellationToken ct = default);
}

/// <summary>
/// Implements core order business rules: all-or-nothing stock validation,
/// stock deduction/restoration, purchase-time price snapshots, ownership checks,
/// and the one-way order status workflow.
/// </summary>
public class OrderService(AppDbContext db) : IOrderService
{
    public async Task<OrderResponse> PlaceOrderAsync(int userId, CreateOrderRequest request, CancellationToken ct = default)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            throw new BadRequestException("Order must contain at least one item.");
        }

        if (request.Items.Any(i => i.ProductId <= 0 || i.Quantity <= 0))
        {
            throw new BadRequestException("Each order item must have a valid productId and a quantity greater than zero.");
        }

        // Combine duplicate product lines so stock validation checks the total requested quantity per product.
        var groupedItems = request.Items
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(x => x.Quantity)))
            .ToList();

        var productIds = groupedItems.Select(g => g.ProductId).ToList();

        // Explicit transaction ensures all-or-nothing persistence across stock updates and order creation.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var products = await db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        // Verify every requested product exists before checking stock.
        foreach (var (productId, _) in groupedItems)
        {
            if (!products.ContainsKey(productId))
            {
                throw new NotFoundException($"Product {productId} not found.");
            }
        }

        // Validate stock for ALL items before mutating any entity.
        foreach (var (productId, quantity) in groupedItems)
        {
            var product = products[productId];
            if (product.StockQuantity < quantity)
            {
                throw new ConflictException(
                    $"Insufficient stock for product '{product.Name}'. Available: {product.StockQuantity}, requested: {quantity}.");
            }
        }

        // Deduct stock and snapshot each product's current price onto OrderItem.UnitPrice.
        var orderItems = new List<OrderItem>();
        foreach (var (productId, quantity) in groupedItems)
        {
            var product = products[productId];
            product.StockQuantity -= quantity;

            orderItems.Add(new OrderItem
            {
                ProductId = product.Id,
                Product = product,
                Quantity = quantity,
                UnitPrice = product.Price
            });
        }

        var order = new Order
        {
            UserId = userId,
            CreatedDate = DateTime.UtcNow,
            Status = OrderStatus.Pending,
            TotalAmount = orderItems.Sum(i => i.Quantity * i.UnitPrice),
            Items = orderItems
        };

        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return MapToResponse(order);
    }

    public async Task<OrderResponse> GetOrderByIdAsync(int orderId, int requestingUserId, bool isAdmin, CancellationToken ct = default)
    {
        var order = await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new NotFoundException($"Order {orderId} not found.");

        // Customers can only view their own orders; Admins can view any order.
        if (!isAdmin && order.UserId != requestingUserId)
        {
            throw new ForbiddenException("You do not have permission to view this order.");
        }

        return MapToResponse(order);
    }

    public async Task<PagedResult<OrderResponse>> GetMyOrdersAsync(
        int userId,
        int page = 1,
        int pageSize = 10,
        OrderStatus? status = null,
        CancellationToken ct = default)
    {
        // Guard against invalid pagination parameters.
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Orders
            .AsNoTracking()
            .Where(o => o.UserId == userId);

        // Optional status filter (bonus query parameter).
        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)normalizedPageSize);

        var orders = await query
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .OrderByDescending(o => o.CreatedDate)
            .ThenByDescending(o => o.Id)
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToListAsync(ct);

        var items = orders.Select(MapToResponse).ToList();
        return new PagedResult<OrderResponse>(items, normalizedPage, normalizedPageSize, totalCount, totalPages);
    }

    public async Task<OrderResponse> CancelOrderAsync(int orderId, int requestingUserId, bool isAdmin, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var order = await db.Orders
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new NotFoundException($"Order {orderId} not found.");

        if (!isAdmin && order.UserId != requestingUserId)
        {
            throw new ForbiddenException("You do not have permission to cancel this order.");
        }

        // Business rule: orders can only be cancelled while Pending or Confirmed.
        if (order.Status is not (OrderStatus.Pending or OrderStatus.Confirmed))
        {
            throw new ConflictException($"Order in '{order.Status}' status cannot be cancelled.");
        }

        // Restore reserved stock back to each product.
        foreach (var item in order.Items)
        {
            if (item.Product is not null)
            {
                item.Product.StockQuantity += item.Quantity;
            }
        }

        order.Status = OrderStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return MapToResponse(order);
    }

    public async Task<OrderResponse> AdvanceStatusAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new NotFoundException($"Order {orderId} not found.");

        // Enforce strict one-way progression: Pending -> Confirmed -> Shipped -> Delivered.
        order.Status = order.Status switch
        {
            OrderStatus.Pending => OrderStatus.Confirmed,
            OrderStatus.Confirmed => OrderStatus.Shipped,
            OrderStatus.Shipped => OrderStatus.Delivered,
            _ => throw new ConflictException($"Order in '{order.Status}' status cannot advance further.")
        };

        await db.SaveChangesAsync(ct);
        return MapToResponse(order);
    }

    private static OrderResponse MapToResponse(Order order)
    {
        var items = order.Items
            .Select(i => new OrderItemResponse(
                i.ProductId,
                i.Product?.Name ?? string.Empty,
                i.Quantity,
                i.UnitPrice,
                i.Quantity * i.UnitPrice))
            .ToList();

        return new OrderResponse(
            order.Id,
            order.UserId,
            order.CreatedDate,
            order.Status.ToString(),
            order.TotalAmount,
            items);
    }
}
