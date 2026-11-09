using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

// A standalone switch is removed before the configuration command-line parser runs.
var initializeDatabase = args.Contains("--initialize-database", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(x => x != "--initialize-database").ToArray());
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddControllers(options => options.SslPort = builder.Configuration.GetValue<int?>("HttpsPort")
    ?? (builder.Environment.IsDevelopment() ? 7081 : null));
builder.Services.AddAuthentication(IdentityConstants.BearerScheme)
    .AddBearerToken(IdentityConstants.BearerScheme, options => options.BearerTokenExpiration = TimeSpan.FromMinutes(30));
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Tenant", policy => policy.RequireRole("Tenant"));
    options.AddPolicy("Landlord", policy => policy.RequireRole("Landlord"));
    options.AddPolicy("Administrator", policy => policy.RequireRole("Administrator"));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddConcurrencyLimiter("photo-uploads", limiter => { limiter.PermitLimit = 2; limiter.QueueLimit = 0; });
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        await context.HttpContext.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
        { Status = 429, Title = "Too many account attempts. Please wait a minute before trying again." }, cancellationToken);
    };
    options.AddPolicy("accounts", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
});
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.SwaggerDoc("v1", new()
{
    Title = "KhayaMap discovery API", Version = "v1",
    Description = "Public, published, available accommodation. Coordinates are public approximate locations. Development demonstration records are explicitly labelled."
}));

var app = builder.Build();
if (initializeDatabase)
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().InitializeAsync(CancellationToken.None);
    return;
}
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    try { await next(context); }
    catch (ListingOperationException exception) when (!context.Response.HasStarted)
    {
        context.Response.Clear();
        context.Response.StatusCode = exception.StatusCode;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
        { Status = exception.StatusCode, Title = exception.Message }, context.RequestAborted);
    }
});
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
// Identity's opaque tokens are decrypted by the framework. Recheck the persisted security stamp
// on every authenticated call so logout, lockout, and account removal take effect immediately.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated is true)
    {
        var current = await context.RequestServices.GetRequiredService<IAccountService>().ValidateAsync(context.User);
        if (current is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        context.User = current;
    }
    await next(context);
});
app.UseAuthorization();
app.MapControllers();
app.Run();
