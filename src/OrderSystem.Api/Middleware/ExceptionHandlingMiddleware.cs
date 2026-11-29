using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrderSystem.Api.Domain;

namespace OrderSystem.Api.Middleware;

/// <summary>
/// Global exception-handling middleware that catches all unhandled exceptions
/// and returns a uniform JSON error payload: { status, title, detail, traceId }.
/// </summary>
public class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IHostEnvironment environment)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            // Pass control to the rest of the ASP.NET Core pipeline.
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        // Map known domain/EF exceptions to appropriate HTTP status codes;
        // hide internal error details outside Development.
        var (status, title, detail) = exception switch
        {
            AppException appEx => (appEx.StatusCode, appEx.Title, appEx.Message),
            DbUpdateConcurrencyException => (
                StatusCodes.Status409Conflict,
                "Conflict",
                "The resource was modified by another request. Please retry."),
            _ => (
                StatusCodes.Status500InternalServerError,
                "Internal Server Error",
                environment.IsDevelopment()
                    ? exception.Message
                    : "An unexpected error occurred.")
        };

        if (status >= 500)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
        }
        else
        {
            logger.LogWarning("Request failed with {Status} ({Title}): {Detail}", status, title, detail);
        }

        // Cannot modify status/headers if the response body has already started streaming.
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";

        var payload = new ErrorResponse(
            status,
            title,
            detail,
            context.TraceIdentifier);

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }

    private sealed record ErrorResponse(int Status, string Title, string Detail, string TraceId);
}
