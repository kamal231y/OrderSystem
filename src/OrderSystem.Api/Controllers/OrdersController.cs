using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderSystem.Api.Domain;
using OrderSystem.Api.Dtos;
using OrderSystem.Api.Services;

namespace OrderSystem.Api.Controllers;

/// <summary>
/// Order management endpoints enforcing role-based and owner-based access control.
/// </summary>
[ApiController]
[Route("orders")]
[Authorize]
public class OrdersController(IOrderService orderService) : ControllerBase
{
    /// <summary>Places a new order for the logged-in Customer.</summary>
    [HttpPost]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<OrderResponse>> PlaceOrder([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        var order = await orderService.PlaceOrderAsync(userId, request, ct);
        return CreatedAtAction(nameof(GetById), new { id = order.Id }, order);
    }

    /// <summary>Gets a single order (allowed for the order's owner or an Admin).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderResponse>> GetById(int id, CancellationToken ct)
    {
        var order = await orderService.GetOrderByIdAsync(id, GetCurrentUserId(), IsAdmin(), ct);
        return Ok(order);
    }

    /// <summary>Lists the logged-in Customer's own orders with pagination and optional status filter.</summary>
    [HttpGet]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<PagedResult<OrderResponse>>> GetMyOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] OrderStatus? status = null,
        CancellationToken ct = default)
    {
        var result = await orderService.GetMyOrdersAsync(GetCurrentUserId(), page, pageSize, status, ct);
        return Ok(result);
    }

    /// <summary>Cancels a Pending or Confirmed order and restores product stock (Owner or Admin).</summary>
    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<OrderResponse>> Cancel(int id, CancellationToken ct)
    {
        var order = await orderService.CancelOrderAsync(id, GetCurrentUserId(), IsAdmin(), ct);
        return Ok(order);
    }

    /// <summary>Advances an order one step along Pending -> Confirmed -> Shipped -> Delivered (Admin only).</summary>
    [HttpPut("{id:int}/status")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<OrderResponse>> AdvanceStatus(int id, CancellationToken ct)
    {
        var order = await orderService.AdvanceStatusAsync(id, ct);
        return Ok(order);
    }

    // Extracts the authenticated user's numeric ID from JWT claims.
    private int GetCurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub");

        if (!int.TryParse(raw, out var userId))
        {
            throw new UnauthorizedException("Invalid user token.");
        }

        return userId;
    }

    private bool IsAdmin() => User.IsInRole(nameof(UserRole.Admin));
}
