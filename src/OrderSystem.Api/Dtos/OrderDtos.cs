using System.ComponentModel.DataAnnotations;

namespace OrderSystem.Api.Dtos;

/// <summary>Single product line requested when placing an order.</summary>
public record CreateOrderItemRequest(
    [Range(1, int.MaxValue)] int ProductId,
    [Range(1, int.MaxValue)] int Quantity);

/// <summary>Request payload for POST /orders (must contain at least one item).</summary>
public record CreateOrderRequest(
    [Required, MinLength(1)] List<CreateOrderItemRequest> Items);

/// <summary>Line item details returned inside an OrderResponse.</summary>
public record OrderItemResponse(
    int ProductId,
    string ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

/// <summary>Full order representation returned by order endpoints.</summary>
public record OrderResponse(
    int Id,
    int UserId,
    DateTime CreatedDate,
    string Status,
    decimal TotalAmount,
    List<OrderItemResponse> Items);

/// <summary>Generic pagination envelope used by GET /orders.</summary>
public record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
