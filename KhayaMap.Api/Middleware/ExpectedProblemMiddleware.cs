using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Services;

namespace KhayaMap.Api.Middleware;

public sealed class ExpectedProblemMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (Exception error) when (!context.Response.HasStarted && error is OperationException or ListingOperationException)
        {
            var status = error switch { OperationException operation => operation.StatusCode, ListingOperationException listing => listing.StatusCode, _ => 500 };
            context.Response.Clear(); context.Response.Headers.CacheControl = "no-store";
            await Results.Problem(statusCode: status, title: error.Message).ExecuteAsync(context);
        }
    }
}
