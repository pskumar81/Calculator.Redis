using Calculator.Redis.Infrastructure.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Calculator.Redis.Infrastructure.Services;

/// <summary>
/// Redis distributed lock implementation
/// </summary>
public class RedisLock : IRedisLock
{
    private readonly IDatabase _database;
    private readonly string _key;
    private readonly string _value;
    private readonly TimeSpan _expiration;
    private readonly ILogger<RedisLock> _logger;
    private bool _isReleased;

    public RedisLock(IDatabase database, string key, string value, TimeSpan expiration, ILogger<RedisLock> logger)
    {
        _database = database;
        _key = key;
        _value = value;
        _expiration = expiration;
        _logger = logger;
        AcquiredAt = DateTime.UtcNow;
    }

    public string Resource => _key;
    public string LockId => _value;
    public DateTime AcquiredAt { get; }
    public TimeSpan Expiry => _expiration;
    public bool IsValid => !_isReleased;

    public async Task<bool> ExtendAsync(TimeSpan additionalTime)
    {
        if (_isReleased) return false;

        const string script = @"
            if redis.call('get', KEYS[1]) == ARGV[1] then
                return redis.call('expire', KEYS[1], ARGV[2])
            else
                return 0
            end";

        var result = await _database.ScriptEvaluateAsync(script, new RedisKey[] { _key }, new RedisValue[] { _value, (int)additionalTime.TotalSeconds });
        
        _logger.LogDebug("Extended lock {Key} for {AdditionalTime}: {Result}", _key, additionalTime, result);
        return result.Equals(1);
    }

    public async Task ReleaseAsync()
    {
        if (_isReleased) return;

        const string script = @"
            if redis.call('get', KEYS[1]) == ARGV[1] then
                return redis.call('del', KEYS[1])
            else
                return 0
            end";

        var result = await _database.ScriptEvaluateAsync(script, new RedisKey[] { _key }, new RedisValue[] { _value });
        _isReleased = result.Equals(1);
        
        _logger.LogDebug("Released lock {Key}: {Result}", _key, _isReleased);
    }

    public void Dispose()
    {
        if (!_isReleased)
        {
            ReleaseAsync().GetAwaiter().GetResult();
        }
    }
}

/// <summary>
/// Redis lock manager service implementation
/// </summary>
public class RedisLockManager : IRedisLockManager
{
    private readonly IDatabase _database;
    private readonly ILogger<RedisLockManager> _logger;
    private readonly ILogger<RedisLock> _lockLogger;

    public RedisLockManager(IConnectionMultiplexer connectionMultiplexer, ILoggerFactory loggerFactory)
    {
        _database = connectionMultiplexer.GetDatabase();
        _logger = loggerFactory.CreateLogger<RedisLockManager>();
        _lockLogger = loggerFactory.CreateLogger<RedisLock>();
    }

    public async Task<IRedisLock?> AcquireAsync(string resource, TimeSpan expiry, TimeSpan? timeout = null)
    {
        var lockKey = $"lock:{resource}";
        var lockValue = Guid.NewGuid().ToString();
        var endTime = timeout.HasValue ? DateTime.UtcNow.Add(timeout.Value) : DateTime.UtcNow.AddSeconds(1);

        do
        {
            var acquired = await _database.StringSetAsync(lockKey, lockValue, expiry, When.NotExists);
            
            if (acquired)
            {
                _logger.LogDebug("Acquired lock {Key} with value {Value} for {Expiration}", lockKey, lockValue, expiry);
                return new RedisLock(_database, lockKey, lockValue, expiry, _lockLogger);
            }

            if (timeout.HasValue)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }
        }
        while (timeout.HasValue && DateTime.UtcNow < endTime);

        _logger.LogDebug("Failed to acquire lock {Key} within timeout {Timeout}", lockKey, timeout);
        return null;
    }

    public async Task<bool> ReleaseLockAsync(IRedisLock redisLock)
    {
        await redisLock.ReleaseAsync();
        return redisLock.IsValid;
    }

    public async Task<bool> IsLockedAsync(string resource)
    {
        var lockKey = $"lock:{resource}";
        var exists = await _database.KeyExistsAsync(lockKey);
        return exists;
    }
}