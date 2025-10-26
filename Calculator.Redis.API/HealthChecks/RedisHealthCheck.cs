using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace Calculator.Redis.API.HealthChecks;

/// <summary>
/// Health check for Redis connectivity
/// </summary>
public class RedisHealthCheck : IHealthCheck
{
    private readonly IConnectionMultiplexer _connectionMultiplexer;

    public RedisHealthCheck(IConnectionMultiplexer connectionMultiplexer)
    {
        _connectionMultiplexer = connectionMultiplexer;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, 
        CancellationToken cancellationToken = default)
    {
        try
        {
            var database = _connectionMultiplexer.GetDatabase();
            
            // Test Redis connectivity with a simple ping
            var ping = await database.PingAsync();
            
            if (ping.TotalMilliseconds > 1000)
            {
                return HealthCheckResult.Degraded(
                    $"Redis is responding slowly: {ping.TotalMilliseconds}ms",
                    data: new Dictionary<string, object>
                    {
                        ["ping"] = ping.TotalMilliseconds,
                        ["status"] = "degraded"
                    });
            }

            // Test basic operations
            var testKey = "__health_check__";
            var testValue = DateTime.UtcNow.ToString();
            
            await database.StringSetAsync(testKey, testValue, TimeSpan.FromSeconds(10));
            var retrievedValue = await database.StringGetAsync(testKey);
            await database.KeyDeleteAsync(testKey);

            if (retrievedValue != testValue)
            {
                return HealthCheckResult.Unhealthy(
                    "Redis read/write operations failed",
                    data: new Dictionary<string, object>
                    {
                        ["ping"] = ping.TotalMilliseconds,
                        ["status"] = "failed"
                    });
            }

            return HealthCheckResult.Healthy(
                "Redis is healthy",
                data: new Dictionary<string, object>
                {
                    ["ping"] = ping.TotalMilliseconds,
                    ["status"] = "healthy",
                    ["server"] = _connectionMultiplexer.GetServer(_connectionMultiplexer.GetEndPoints().First()).ToString() ?? "unknown"
                });
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy(
                "Redis health check failed",
                ex,
                data: new Dictionary<string, object>
                {
                    ["status"] = "unhealthy",
                    ["error"] = ex.Message
                });
        }
    }
}