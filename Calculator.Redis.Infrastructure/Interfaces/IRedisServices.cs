using Calculator.Redis.Models;

namespace Calculator.Redis.Infrastructure.Interfaces;

/// <summary>
/// Interface for Redis caching operations
/// </summary>
public interface IRedisCacheService
{
    Task<T?> GetAsync<T>(string key) where T : class;
    Task<bool> SetAsync<T>(string key, T value, TimeSpan? expiry = null) where T : class;
    Task<bool> DeleteAsync(string key);
    Task<bool> ExistsAsync(string key);
    Task<long> IncrementAsync(string key, long value = 1);
    Task<TimeSpan?> GetExpiryAsync(string key);
    Task<bool> ExpireAsync(string key, TimeSpan expiry);
    Task<IEnumerable<string>> GetKeysByPatternAsync(string pattern);
    Task DeleteByPatternAsync(string pattern);
    Task<long> GetKeyCountAsync(string pattern);
    Task<string> GetMemoryUsageAsync();
}

/// <summary>
/// Interface for Redis pub/sub messaging
/// </summary>
public interface IRedisPublisher
{
    Task PublishAsync<T>(string channel, T message) where T : class;
    Task PublishCalculationRequestAsync(CalculationRequest request);
    Task PublishCalculationResponseAsync(CalculationResponse response);
    Task PublishNotificationAsync(string message, string? userId = null);
}

/// <summary>
/// Interface for Redis pub/sub subscription
/// </summary>
public interface IRedisSubscriber
{
    Task SubscribeAsync<T>(string channel, Func<T, Task> handler) where T : class;
    Task SubscribeToCalculationRequestsAsync(Func<CalculationRequest, Task> handler);
    Task SubscribeToCalculationResponsesAsync(Func<CalculationResponse, Task> handler);
    Task SubscribeToNotificationsAsync(Func<string, Task> handler, string? userId = null);
    Task UnsubscribeAsync(string channel);
}

/// <summary>
/// Interface for distributed locking with Redis
/// </summary>
public interface IRedisLockManager
{
    Task<IRedisLock?> AcquireAsync(string resource, TimeSpan expiry, TimeSpan? timeout = null);
    Task<bool> IsLockedAsync(string resource);
}

/// <summary>
/// Represents a distributed lock
/// </summary>
public interface IRedisLock : IDisposable
{
    string Resource { get; }
    string LockId { get; }
    DateTime AcquiredAt { get; }
    TimeSpan Expiry { get; }
    bool IsValid { get; }
    Task<bool> ExtendAsync(TimeSpan extension);
    Task ReleaseAsync();
}

/// <summary>
/// Interface for rate limiting with Redis
/// </summary>
public interface IRedisRateLimiter
{
    Task<RateLimitResult> CheckRateLimitAsync(string key, int maxRequests, TimeSpan window);
    Task<RateLimitResult> CheckRateLimitAsync(string key, int maxRequests, TimeSpan window, int cost);
    Task<long> IncrementAsync(string key, TimeSpan window);
    Task<RateLimitResult> GetRateLimitStatusAsync(string key, TimeSpan window);
    Task<bool> ResetRateLimitAsync(string key);
    Task<bool> ResetAsync(string key);
}

/// <summary>
/// Rate limit check result
/// </summary>
public class RateLimitResult
{
    public bool IsAllowed { get; set; }
    public long CurrentCount { get; set; }
    public long MaxRequests { get; set; }
    public TimeSpan Window { get; set; }
    public TimeSpan? ResetIn { get; set; }
}