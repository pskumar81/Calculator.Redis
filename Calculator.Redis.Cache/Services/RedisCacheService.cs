using System.Text.Json;
using Calculator.Redis.Infrastructure.Configuration;
using Calculator.Redis.Infrastructure.Interfaces;
using Calculator.Redis.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Calculator.Redis.Cache.Services;

/// <summary>
/// Redis cache service implementation
/// </summary>
public class RedisCacheService : IRedisCacheService
{
    private readonly IDatabase _database;
    private readonly RedisSettings _settings;
    private readonly ILogger<RedisCacheService> _logger;

    public RedisCacheService(
        IConnectionMultiplexer connectionMultiplexer,
        IOptions<RedisSettings> settings,
        ILogger<RedisCacheService> logger)
    {
        _database = connectionMultiplexer.GetDatabase();
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<T?> GetAsync<T>(string key) where T : class
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            var value = await _database.StringGetAsync(prefixedKey);

            if (!value.HasValue)
            {
                _logger.LogDebug("Cache miss for key: {Key}", prefixedKey);
                return null;
            }

            var result = JsonSerializer.Deserialize<T>(value!);
            _logger.LogDebug("Cache hit for key: {Key}", prefixedKey);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting value from cache for key: {Key}", key);
            return null;
        }
    }

    public async Task<bool> SetAsync<T>(string key, T value, TimeSpan? expiration = null) where T : class
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            var serializedValue = JsonSerializer.Serialize(value);
            var ttl = expiration ?? TimeSpan.FromMinutes(_settings.DefaultCacheTtlMinutes);

            var success = await _database.StringSetAsync(prefixedKey, serializedValue, ttl);
            _logger.LogDebug("Set cache value for key: {Key} with TTL: {TTL}, Success: {Success}", prefixedKey, ttl, success);
            return success;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting cache value for key: {Key}", key);
            return false;
        }
    }

    public async Task<bool> DeleteAsync(string key)
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            var deleted = await _database.KeyDeleteAsync(prefixedKey);
            _logger.LogDebug("Deleted cache key: {Key}, Success: {Success}", prefixedKey, deleted);
            return deleted;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting cache key: {Key}", key);
            return false;
        }
    }

    public async Task<bool> ExistsAsync(string key)
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            return await _database.KeyExistsAsync(prefixedKey);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking if cache key exists: {Key}", key);
            return false;
        }
    }

    public async Task<long> IncrementAsync(string key, long value = 1)
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            var result = await _database.StringIncrementAsync(prefixedKey, value);
            _logger.LogDebug("Incremented key: {Key} by {Value}, Result: {Result}", prefixedKey, value, result);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error incrementing cache key: {Key}", key);
            return 0;
        }
    }

    public async Task<long> DecrementAsync(string key, long value = 1)
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            var result = await _database.StringDecrementAsync(prefixedKey, value);
            _logger.LogDebug("Decremented key: {Key} by {Value}, Result: {Result}", prefixedKey, value, result);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error decrementing cache key: {Key}", key);
            return 0;
        }
    }

    public Task DeleteByPatternAsync(string pattern)
    {
        try
        {
            var server = _database.Multiplexer.GetServer(_database.Multiplexer.GetEndPoints().First());
            var keys = server.Keys(pattern: pattern);
            
            var tasks = keys.Select(key => _database.KeyDeleteAsync(key));
            return Task.WhenAll(tasks);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting cache keys by pattern: {Pattern}", pattern);
            return Task.CompletedTask;
        }
    }

    public Task<long> GetKeyCountAsync(string pattern)
    {
        try
        {
            var server = _database.Multiplexer.GetServer(_database.Multiplexer.GetEndPoints().First());
            var keys = server.Keys(pattern: pattern);
            return Task.FromResult((long)keys.Count());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting key count for pattern: {Pattern}", pattern);
            return Task.FromResult(0L);
        }
    }

    public async Task<TimeSpan?> GetExpiryAsync(string key)
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            return await _database.KeyTimeToLiveAsync(prefixedKey);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting expiry for cache key: {Key}", key);
            return null;
        }
    }

    public async Task<bool> ExpireAsync(string key, TimeSpan expiry)
    {
        try
        {
            var prefixedKey = GetPrefixedKey(key);
            var success = await _database.KeyExpireAsync(prefixedKey, expiry);
            _logger.LogDebug("Set expiry for key: {Key} to {Expiry}, Success: {Success}", prefixedKey, expiry, success);
            return success;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting expiry for cache key: {Key}", key);
            return false;
        }
    }

    public async Task<IEnumerable<string>> GetKeysByPatternAsync(string pattern)
    {
        try
        {
            var server = _database.Multiplexer.GetServer(_database.Multiplexer.GetEndPoints().First());
            var keys = server.Keys(pattern: pattern);
            return keys.Select(k => k.ToString());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting keys by pattern: {Pattern}", pattern);
            return Enumerable.Empty<string>();
        }
    }

    public async Task<string> GetMemoryUsageAsync()
    {
        try
        {
            var server = _database.Multiplexer.GetServer(_database.Multiplexer.GetEndPoints().First());
            var info = await server.InfoAsync("memory");
            
            // Parse memory info - look for used_memory_human
            foreach (var group in info)
            {
                var memoryLine = group.FirstOrDefault(kv => kv.Key == "used_memory_human");
                if (!string.IsNullOrEmpty(memoryLine.Value))
                {
                    return memoryLine.Value;
                }
            }
            return "N/A";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting memory usage");
            return "N/A";
        }
    }

    private string GetPrefixedKey(string key)
    {
        return key.StartsWith(_settings.CacheKeyPrefix) 
            ? key 
            : $"{_settings.CacheKeyPrefix}{key}";
    }
}