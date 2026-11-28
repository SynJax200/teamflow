using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TeamFlow.Application.Common;
using TeamFlow.Domain.Exceptions;

namespace TeamFlow.Api.Security;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            var correlationId = context.TraceIdentifier;
            var (status, title, detail) = exception switch
            {
                ValidationException => (StatusCodes.Status400BadRequest, "Validation failed", "One or more fields are invalid."),
                DomainException => (StatusCodes.Status422UnprocessableEntity, "Domain rule violated", exception.Message),
                ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden", exception.Message),
                UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized", exception.Message),
                KeyNotFoundException => (StatusCodes.Status404NotFound, "Resource not found", exception.Message),
                DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Concurrent update", "The resource changed before your update completed. Refresh and try again."),
                DbUpdateException => (StatusCodes.Status409Conflict, "Data conflict", "The request conflicts with an existing database constraint."),
                InvalidOperationException => (StatusCodes.Status409Conflict, "Request conflict", exception.Message),
                _ => (StatusCodes.Status500InternalServerError, "Unexpected error", "An unexpected error occurred.")
            };

            if (status == StatusCodes.Status500InternalServerError)
                _logger.LogError(exception, "Unhandled request failure for {Method} {Path}", context.Request.Method, context.Request.Path);

            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            };
            problem.Extensions["correlationId"] = correlationId;
            if (exception is ValidationException validation)
                problem.Extensions["errors"] = validation.Errors.GroupBy(x => x.PropertyName).ToDictionary(x => x.Key, x => x.Select(y => y.ErrorMessage).ToArray());
            await context.Response.WriteAsJsonAsync(problem);
        }
    }
}
