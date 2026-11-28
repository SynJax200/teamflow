using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using TeamFlow.Application.Abstractions;

namespace TeamFlow.Api.Security;

public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;

    public TenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IMembershipService memberships, ITenantContext tenant)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<RequireWorkspaceAttribute>() is null || context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        if (!Guid.TryParse(context.Request.Headers["X-Workspace-Id"], out var workspaceId))
        {
            await WriteProblemAsync(context, StatusCodes.Status400BadRequest, "A valid X-Workspace-Id header is required.");
            return;
        }
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "Authentication is required.");
            return;
        }

        var role = await memberships.ValidateAsync(userId, workspaceId, context.RequestAborted);
        if (role is null)
        {
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden, "Active workspace membership is required.");
            return;
        }

        tenant.SetWorkspace(workspaceId, userId, role.Value);
        await _next(context);
    }

    private static async Task WriteProblemAsync(HttpContext context, int statusCode, string detail)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = statusCode == StatusCodes.Status403Forbidden ? "Forbidden" : "Invalid workspace selection",
            Detail = detail,
            Instance = context.Request.Path
        });
    }
}
