using Calculator.Redis.Models;

namespace Calculator.Redis.Infrastructure.Interfaces;

public interface IRedisPublisher
{
    Task PublishCalculationRequestAsync(CalculationRequest request);
    Task PublishCalculationResponseAsync(CalculationResponse response);
    Task PublishNotificationAsync(string message, object? data = null);
}

public interface IRedisSubscriber
{
    Task SubscribeToCalculationRequestsAsync(Func<CalculationRequest, Task> messageHandler);
    Task SubscribeToCalculationResponsesAsync(Func<CalculationResponse, Task> messageHandler);
    Task SubscribeToNotificationsAsync(Func<string, Task> messageHandler);
}

public interface IRedisLockService
{
    Task<bool> AcquireLockAsync(string lockKey, TimeSpan expiry, string lockValue);
    Task<bool> ReleaseLockAsync(string lockKey, string lockValue);
    Task<bool> RenewLockAsync(string lockKey, string lockValue, TimeSpan expiry);
}

public interface IRateLimitService
{
    Task<bool> IsAllowedAsync(string identifier, int maxRequests, TimeSpan window);
    Task<RateLimitInfo> GetRateLimitInfoAsync(string identifier, TimeSpan window);
}

public class RateLimitInfo
{
    public int RequestCount { get; set; }
    public TimeSpan TimeRemaining { get; set; }
    public bool IsAllowed { get; set; }
}