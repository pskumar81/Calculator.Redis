using Calculator.Redis.Infrastructure.Interfaces;
using Calculator.Redis.Models;
using Microsoft.AspNetCore.Mvc;

namespace Calculator.Redis.API.Controllers;

/// <summary>
/// Calculator API controller with Redis caching, rate limiting, and pub/sub integration
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class CalculatorController : ControllerBase
{
    private readonly IRedisCacheService _cacheService;
    private readonly IRedisPublisher _publisher;
    private readonly IRedisLockManager _lockManager;
    private readonly IRedisRateLimiter _rateLimiter;
    private readonly ILogger<CalculatorController> _logger;

    public CalculatorController(
        IRedisCacheService cacheService,
        IRedisPublisher publisher,
        IRedisLockManager lockManager,
        IRedisRateLimiter rateLimiter,
        ILogger<CalculatorController> logger)
    {
        _cacheService = cacheService;
        _publisher = publisher;
        _lockManager = lockManager;
        _rateLimiter = rateLimiter;
        _logger = logger;
    }

    /// <summary>
    /// Perform basic arithmetic operations with caching
    /// </summary>
    [HttpPost("calculate")]
    public async Task<ActionResult<CalculationResponse>> Calculate([FromBody] CalculationRequest request)
    {
        // Rate limiting check
        var clientId = GetClientId();
        var rateLimitResult = await _rateLimiter.CheckRateLimitAsync(
            $"calculate:{clientId}", 
            100, // 100 requests per minute
            TimeSpan.FromMinutes(1)
        );

        if (!rateLimitResult.IsAllowed)
        {
            return StatusCode(429, new { 
                error = "Rate limit exceeded",
                limit = rateLimitResult.MaxRequests,
                current = rateLimitResult.CurrentCount,
                resetIn = rateLimitResult.ResetIn
            });
        }

        try
        {
            // Generate cache key based on operation and operands
            var cacheKey = GenerateCacheKey(request);
            
            // Try to get from cache first (cache-aside pattern)
            var cachedResult = await _cacheService.GetAsync<CalculationResponse>(cacheKey);
            if (cachedResult != null)
            {
                _logger.LogInformation("Cache hit for calculation: {Operation} {Value1} {Value2}", 
                    request.Operation, request.Value1, request.Value2);
                
                cachedResult.FromCache = true;
                cachedResult.CachedTime = DateTime.UtcNow;
                return Ok(cachedResult);
            }

            _logger.LogInformation("Cache miss for calculation: {Operation} {Value1} {Value2}", 
                request.Operation, request.Value1, request.Value2);

            // Perform calculation
            var result = PerformCalculation(request);

            // Cache the result with TTL
            await _cacheService.SetAsync(cacheKey, result, TimeSpan.FromMinutes(30));

            // Publish calculation event for analytics/logging
            await _publisher.PublishCalculationResponseAsync(result);

            return Ok(result);
        }
        catch (DivideByZeroException)
        {
            return BadRequest(new { error = "Division by zero is not allowed" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error performing calculation");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    /// <summary>
    /// Perform async calculation using pub/sub pattern
    /// </summary>
    [HttpPost("calculate-async")]
    public async Task<ActionResult<string>> CalculateAsync([FromBody] CalculationRequest request)
    {
        try
        {
            // Generate unique request ID
            request.Id = Guid.NewGuid().ToString();
            request.Timestamp = DateTime.UtcNow;

            // Publish calculation request to worker
            await _publisher.PublishCalculationRequestAsync(request);

            _logger.LogInformation("Published async calculation request {RequestId}", request.Id);

            return Ok(new { 
                requestId = request.Id, 
                message = "Calculation request submitted. Use /result/{requestId} to check status." 
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error submitting async calculation");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    /// <summary>
    /// Get async calculation result
    /// </summary>
    [HttpGet("result/{requestId}")]
    public async Task<ActionResult<CalculationResponse>> GetResult(string requestId)
    {
        try
        {
            var resultKey = $"result:{requestId}";
            var result = await _cacheService.GetAsync<CalculationResponse>(resultKey);

            if (result == null)
            {
                return NotFound(new { error = "Result not found or calculation still in progress" });
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving calculation result");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    /// <summary>
    /// Warm up cache with common calculations
    /// </summary>
    [HttpPost("cache/warmup")]
    public async Task<ActionResult> WarmUpCache()
    {
        try
        {
            var commonCalculations = new[]
            {
                new CalculationRequest { Operation = OperationType.Add, Value1 = 1, Value2 = 1 },
                new CalculationRequest { Operation = OperationType.Subtract, Value1 = 10, Value2 = 5 },
                new CalculationRequest { Operation = OperationType.Multiply, Value1 = 2, Value2 = 3 },
                new CalculationRequest { Operation = OperationType.Divide, Value1 = 10, Value2 = 2 }
            };

            var tasks = commonCalculations.Select(async calc =>
            {
                var result = PerformCalculation(calc);
                var cacheKey = GenerateCacheKey(calc);
                await _cacheService.SetAsync(cacheKey, result, TimeSpan.FromHours(1));
            });

            await Task.WhenAll(tasks);

            _logger.LogInformation("Cache warmed up with {Count} common calculations", commonCalculations.Length);
            return Ok(new { message = "Cache warmed up successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error warming up cache");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    /// <summary>
    /// Invalidate cache for specific calculation or pattern
    /// </summary>
    [HttpDelete("cache/invalidate")]
    public async Task<ActionResult> InvalidateCache([FromQuery] string? pattern = null)
    {
        try
        {
            if (string.IsNullOrEmpty(pattern))
            {
                // Clear all calculator cache entries
                await _cacheService.DeleteByPatternAsync("calc:*");
                _logger.LogInformation("Invalidated all calculator cache entries");
            }
            else
            {
                await _cacheService.DeleteByPatternAsync($"calc:{pattern}*");
                _logger.LogInformation("Invalidated cache entries matching pattern: {Pattern}", pattern);
            }

            return Ok(new { message = "Cache invalidated successfully" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error invalidating cache");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    /// <summary>
    /// Get cache statistics
    /// </summary>
    [HttpGet("cache/stats")]
    public async Task<ActionResult> GetCacheStats()
    {
        try
        {
            var keyCount = await _cacheService.GetKeyCountAsync("calc:*");
            var memoryUsage = await _cacheService.GetMemoryUsageAsync();

            return Ok(new
            {
                totalKeys = keyCount,
                memoryUsage = memoryUsage,
                timestamp = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving cache statistics");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    /// <summary>
    /// Perform batch calculations with distributed locking
    /// </summary>
    [HttpPost("batch")]
    public async Task<ActionResult<CalculationResponse[]>> BatchCalculate([FromBody] CalculationRequest[] requests)
    {
        if (requests.Length > 10)
        {
            return BadRequest(new { error = "Maximum 10 calculations per batch" });
        }

        var clientId = GetClientId();
        var lockKey = $"batch:{clientId}";

        // Use distributed lock to prevent concurrent batch operations from same client
        using var distributedLock = await _lockManager.AcquireAsync(
            lockKey, 
            TimeSpan.FromMinutes(5), 
            TimeSpan.FromSeconds(10)
        );

        if (distributedLock == null)
        {
            return Conflict(new { error = "Another batch operation is in progress" });
        }

        try
        {
            var results = new List<CalculationResponse>();

            foreach (var request in requests)
            {
                var cacheKey = GenerateCacheKey(request);
                var cachedResult = await _cacheService.GetAsync<CalculationResponse>(cacheKey);

                if (cachedResult != null)
                {
                    cachedResult.FromCache = true;
                    results.Add(cachedResult);
                }
                else
                {
                    var result = PerformCalculation(request);
                    await _cacheService.SetAsync(cacheKey, result, TimeSpan.FromMinutes(30));
                    results.Add(result);
                }
            }

            _logger.LogInformation("Completed batch calculation with {Count} operations", requests.Length);
            return Ok(results.ToArray());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error performing batch calculation");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    #region Private Methods

    private CalculationResponse PerformCalculation(CalculationRequest request)
    {
        double result = request.Operation switch
        {
            OperationType.Add => request.Value1 + request.Value2,
            OperationType.Subtract => request.Value1 - request.Value2,
            OperationType.Multiply => request.Value1 * request.Value2,
            OperationType.Divide => request.Value2 == 0 
                ? throw new DivideByZeroException() 
                : request.Value1 / request.Value2,
            _ => throw new ArgumentException("Invalid operation")
        };

        return new CalculationResponse
        {
            Id = request.Id ?? Guid.NewGuid().ToString(),
            Operation = request.Operation,
            Value1 = request.Value1,
            Value2 = request.Value2,
            Result = result,
            Timestamp = DateTime.UtcNow,
            FromCache = false
        };
    }

    private string GenerateCacheKey(CalculationRequest request)
    {
        return $"calc:{request.Operation}:{request.Value1}:{request.Value2}";
    }

    private string GetClientId()
    {
        // Use IP address and User-Agent as client identifier
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var userAgent = HttpContext.Request.Headers.UserAgent.ToString();
        return $"{ip}:{userAgent?.GetHashCode() ?? 0}";
    }

    #endregion
}