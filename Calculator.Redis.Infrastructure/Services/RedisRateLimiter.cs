using Calculator.Redis.Infrastructure.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Calculator.Redis.Infrastructure.Services;

/// <summary>
/// Redis rate limiter service implementation using sliding window algorithm
/// </summary>
public class RedisRateLimiter : IRedisRateLimiter
{
    private readonly IDatabase _database;
    private readonly ILogger<RedisRateLimiter> _logger;

    public RedisRateLimiter(IConnectionMultiplexer connectionMultiplexer, ILogger<RedisRateLimiter> logger)
    {
        _database = connectionMultiplexer.GetDatabase();
        _logger = logger;
    }

    public async Task<RateLimitResult> CheckRateLimitAsync(string key, int maxRequests, TimeSpan window)
    {
        return await CheckRateLimitAsync(key, maxRequests, window, 1);
    }

    public async Task<RateLimitResult> CheckRateLimitAsync(string key, int maxRequests, TimeSpan window, int cost)
    {
        var rateLimitKey = $"rate_limit:{key}";
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var windowStart = now - (long)window.TotalMilliseconds;

        // Lua script for atomic sliding window rate limiting with cost
        const string script = @"
            local key = KEYS[1]
            local window_start = ARGV[1]
            local now = ARGV[2]
            local limit = tonumber(ARGV[3])
            local cost = tonumber(ARGV[4])
            local ttl = tonumber(ARGV[5])

            -- Remove expired entries
            redis.call('ZREMRANGEBYSCORE', key, '-inf', window_start)

            -- Get current count (sum of scores in the sorted set)
            local current = 0
            local entries = redis.call('ZRANGE', key, 0, -1, 'WITHSCORES')
            for i = 2, #entries, 2 do
                current = current + tonumber(entries[i])
            end

            if current + cost <= limit then
                -- Add new entry with cost as score
                redis.call('ZADD', key, cost, now)
                redis.call('EXPIRE', key, ttl)
                return {1, current + cost, limit - current - cost}
            else
                return {0, current, limit - current}
            end";

        var ttlSeconds = (int)Math.Ceiling(window.TotalSeconds);
        var result = await _database.ScriptEvaluateAsync(
            script,
            new RedisKey[] { rateLimitKey },
            new RedisValue[] { windowStart, now, maxRequests, cost, ttlSeconds }
        );

        var resultArray = (RedisValue[])result!;
        var allowed = resultArray[0].Equals(1);
        var currentCount = (long)resultArray[1];
        var remaining = (long)resultArray[2];

        var resetTime = window;

        _logger.LogDebug("Rate limit check for {Key} with cost {Cost}: Allowed={Allowed}, Current={Current}, Remaining={Remaining}", 
            key, cost, allowed, currentCount, remaining);

        return new RateLimitResult
        {
            IsAllowed = allowed,
            CurrentCount = currentCount,
            MaxRequests = maxRequests,
            Window = window,
            ResetIn = resetTime
        };
    }

    public async Task<bool> ResetRateLimitAsync(string key)
    {
        var rateLimitKey = $"rate_limit:{key}";
        var deleted = await _database.KeyDeleteAsync(rateLimitKey);
        
        _logger.LogDebug("Reset rate limit for {Key}: {Deleted}", key, deleted);
        return deleted;
    }

    public async Task<bool> ResetAsync(string key)
    {
        return await ResetRateLimitAsync(key);
    }

    public async Task<long> IncrementAsync(string key, TimeSpan window)
    {
        var result = await CheckRateLimitAsync(key, int.MaxValue, window, 1);
        return result.CurrentCount;
    }

    public async Task<RateLimitResult> GetRateLimitStatusAsync(string key, TimeSpan window)
    {
        var rateLimitKey = $"rate_limit:{key}";
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var windowStart = now - (long)window.TotalMilliseconds;

        // Remove expired entries and count current usage
        await _database.SortedSetRemoveRangeByScoreAsync(rateLimitKey, double.NegativeInfinity, windowStart);
        var currentCount = await _database.SortedSetLengthAsync(rateLimitKey);

        return new RateLimitResult
        {
            IsAllowed = true, // Status check doesn't affect allowance
            CurrentCount = currentCount,
            MaxRequests = 0, // Not applicable for status check
            Window = window,
            ResetIn = window
        };
    }
}