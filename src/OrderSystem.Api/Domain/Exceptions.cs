namespace OrderSystem.Api.Domain;

/// <summary>
/// Base class for domain/application exceptions that map directly to HTTP error responses
/// in ExceptionHandlingMiddleware.
/// </summary>
public abstract class AppException(string message) : Exception(message)
{
    public abstract int StatusCode { get; }
    public abstract string Title { get; }
}

/// <summary>Thrown when request data violates input/domain validation rules (HTTP 400).</summary>
public sealed class BadRequestException(string message) : AppException(message)
{
    public override int StatusCode => StatusCodes.Status400BadRequest;
    public override string Title => "Bad Request";
}

/// <summary>Thrown when authentication fails or token claims are invalid (HTTP 401).</summary>
public sealed class UnauthorizedException(string message) : AppException(message)
{
    public override int StatusCode => StatusCodes.Status401Unauthorized;
    public override string Title => "Unauthorized";
}

/// <summary>Thrown when an authenticated user lacks permission for a resource (HTTP 403).</summary>
public sealed class ForbiddenException(string message) : AppException(message)
{
    public override int StatusCode => StatusCodes.Status403Forbidden;
    public override string Title => "Forbidden";
}

/// <summary>Thrown when a requested Product or Order does not exist (HTTP 404).</summary>
public sealed class NotFoundException(string message) : AppException(message)
{
    public override int StatusCode => StatusCodes.Status404NotFound;
    public override string Title => "Not Found";
}

/// <summary>Thrown on state/stock conflicts such as insufficient stock or invalid status transitions (HTTP 409).</summary>
public sealed class ConflictException(string message) : AppException(message)
{
    public override int StatusCode => StatusCodes.Status409Conflict;
    public override string Title => "Conflict";
}
