using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderSystem.Api.Dtos;
using OrderSystem.Api.Services;

namespace OrderSystem.Api.Controllers;

/// <summary>
/// Product catalog endpoints. Listing is open to any authenticated user;
/// creating and updating require the Admin role.
/// </summary>
[ApiController]
[Route("products")]
[Authorize]
public class ProductsController(IProductService productService) : ControllerBase
{
    /// <summary>Lists all products (any logged-in user).</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> GetAll(CancellationToken ct)
    {
        var products = await productService.GetAllAsync(ct);
        return Ok(products);
    }

    /// <summary>Creates a new product (Admin only).</summary>
    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ProductResponse>> Create([FromBody] CreateProductRequest request, CancellationToken ct)
    {
        var created = await productService.CreateAsync(request, ct);
        return Created($"/products/{created.Id}", created);
    }

    /// <summary>Updates an existing product by ID (Admin only).</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ProductResponse>> Update(int id, [FromBody] UpdateProductRequest request, CancellationToken ct)
    {
        var updated = await productService.UpdateAsync(id, request, ct);
        return Ok(updated);
    }
}
