using System.ComponentModel.DataAnnotations;

namespace OrderSystem.Api.Dtos;

/// <summary>Request payload for POST /auth/login.</summary>
public record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Password);

/// <summary>Response returned on successful login, containing the signed JWT.</summary>
public record LoginResponse(
    string Token,
    DateTime ExpiresAt,
    string Email,
    string Role);
