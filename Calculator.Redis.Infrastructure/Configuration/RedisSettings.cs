namespace Calculator.Redis.Infrastructure.Configuration;

public class RedisSettings
{
    public const string SectionName = "Redis";
    
    public string ConnectionString { get; set; } = "localhost:6379";
    public string RequestChannel { get; set; } = "calculation:requests";
    public string ResponseChannel { get; set; } = "calculation:responses";
    public string NotificationChannel { get; set; } = "calculation:notifications";
    public int DefaultCacheTtlMinutes { get; set; } = 30;
    public int RateLimitWindowMinutes { get; set; } = 1;
    public int RateLimitMaxRequests { get; set; } = 100;
    public string CacheKeyPrefix { get; set; } = "calc:";
    public string LockKeyPrefix { get; set; } = "lock:";
}