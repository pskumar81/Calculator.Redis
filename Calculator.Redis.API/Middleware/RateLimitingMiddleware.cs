using Calculator.Redis.Infrastructure.Interfaces;
using System.Text.Json;

namespace Calculator.Redis.API.Middleware;

/// <summary>
/// Rate limiting middleware using Redis
/// </summary>
public class RateLimitingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IRedisRateLimiter _rateLimiter;
    private readonly ILogger<RateLimitingMiddleware> _logger;

    public RateLimitingMiddleware(
        RequestDelegate next,
        IRedisRateLimiter rateLimiter,
        ILogger<RateLimitingMiddleware> logger)
    {
        _next = next;
        _rateLimiter = rateLimiter;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Skip rate limiting for certain paths
        if (ShouldSkipRateLimit(context.Request.Path))
        {
            await _next(context);
            return;
        }

        var clientId = GetClientId(context);
        var endpoint = GetEndpointKey(context);
        var rateLimitKey = $"global:{clientId}:{endpoint}";

        try
        {
            // Global rate limit: 1000 requests per hour per client per endpoint
            var rateLimitResult = await _rateLimiter.CheckRateLimitAsync(
                rateLimitKey,
                1000,
                TimeSpan.FromHours(1)
            );

            if (!rateLimitResult.IsAllowed)
            {
                _logger.LogWarning("Rate limit exceeded for client {ClientId} on endpoint {Endpoint}", 
                    clientId, endpoint);

                context.Response.StatusCode = 429;
                context.Response.ContentType = "application/json";

                // Add rate limit headers
                context.Response.Headers["X-RateLimit-Limit"] = rateLimitResult.MaxRequests.ToString();
                context.Response.Headers["X-RateLimit-Remaining"] = "0";
                context.Response.Headers["X-RateLimit-Reset"] = DateTimeOffset.UtcNow.Add(rateLimitResult.ResetIn ?? TimeSpan.Zero).ToUnixTimeSeconds().ToString();

                var errorResponse = new
                {
                    error = "Rate limit exceeded",
                    message = "Too many requests. Please try again later.",
                    details = new
                    {
                        limit = rateLimitResult.MaxRequests,
                        current = rateLimitResult.CurrentCount,
                        resetIn = rateLimitResult.ResetIn?.TotalSeconds
                    }
                };

                await context.Response.WriteAsync(JsonSerializer.Serialize(errorResponse));
                return;
            }

            // Add rate limit headers to successful responses
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-RateLimit-Limit"] = rateLimitResult.MaxRequests.ToString();
                context.Response.Headers["X-RateLimit-Remaining"] = Math.Max(0, rateLimitResult.MaxRequests - rateLimitResult.CurrentCount).ToString();
                context.Response.Headers["X-RateLimit-Reset"] = DateTimeOffset.UtcNow.Add(rateLimitResult.ResetIn ?? TimeSpan.Zero).ToUnixTimeSeconds().ToString();
                return Task.CompletedTask;
            });

            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in rate limiting middleware");
            await _next(context);
        }
    }

    private bool ShouldSkipRateLimit(PathString path)
    {
        var skipPaths = new[]
        {
            "/health",
            "/metrics",
            "/swagger",
            "/api/calculator/cache/stats"
        };

        return skipPaths.Any(skipPath => path.StartsWithSegments(skipPath));
    }

    private string GetClientId(HttpContext context)
    {
        // Try to get client ID from header first
        if (context.Request.Headers.TryGetValue("X-Client-ID", out var clientIdHeader))
        {
            return clientIdHeader.ToString();
        }

        // Fall back to IP + User-Agent
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var userAgent = context.Request.Headers.UserAgent.ToString();
        return $"{ip}:{userAgent?.GetHashCode() ?? 0}";
    }

    private string GetEndpointKey(HttpContext context)
    {
        var method = context.Request.Method;
        var path = context.Request.Path.Value ?? "";
        
        // Normalize path by removing route parameters
        path = path.ToLowerInvariant();
        
        // Replace common route parameters with placeholders
        if (path.Contains("/result/"))
        {
            path = "/api/calculator/result/{id}";
        }

        return $"{method}:{path}";
    }
}