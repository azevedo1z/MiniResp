using System.Globalization;
using Microsoft.AspNetCore.Diagnostics;
using RushHour.Api.Abstractions;

namespace RushHour.Api.Endpoints;

/// <summary>
/// Fail closed: when the inventory backend cannot decide, answer 503 with Retry-After
/// instead of a generic 500, so clients know it is temporary and when to come back.
/// </summary>
public sealed class InventoryUnavailableExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not InventoryUnavailableException unavailable)
            return false;

        var retryAfterSeconds = (int)Math.Ceiling(unavailable.RetryAfter.TotalSeconds);
        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
        await httpContext.Response.WriteAsJsonAsync(new { error = "inventory_unavailable" }, cancellationToken);
        return true;
    }
}
