using System.ComponentModel.DataAnnotations;

namespace OrderSystem.Api.Dtos;

/// <summary>Request payload for POST /products (Admin only).</summary>
public record CreateProductRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [Range(0.01, 1_000_000_000)] decimal Price,
    [Range(0, int.MaxValue)] int StockQuantity);

/// <summary>Request payload for PUT /products/{id} (Admin only).</summary>
public record UpdateProductRequest(
    [Required, StringLength(200, MinimumLength = 1)] string Name,
    [Range(0.01, 1_000_000_000)] decimal Price,
    [Range(0, int.MaxValue)] int StockQuantity);

/// <summary>API representation of a product.</summary>
public record ProductResponse(
    int Id,
    string Name,
    decimal Price,
    int StockQuantity);
