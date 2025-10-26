using System.Text.Json;
using Calculator.Redis.Infrastructure.Configuration;
using Calculator.Redis.Infrastructure.Interfaces;
using Calculator.Redis.Models;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Calculator.Redis.Infrastructure.Services;

/// <summary>
/// Redis publisher service implementation
/// </summary>
public class RedisPublisher : IRedisPublisher
{
    private readonly ISubscriber _subscriber;
    private readonly RedisSettings _settings;

    public RedisPublisher(IConnectionMultiplexer connectionMultiplexer, IOptions<RedisSettings> settings)
    {
        _subscriber = connectionMultiplexer.GetSubscriber();
        _settings = settings.Value;
    }

    public async Task PublishAsync<T>(string channel, T message) where T : class
    {
        var serializedMessage = JsonSerializer.Serialize(message);
        await _subscriber.PublishAsync(RedisChannel.Literal(channel), serializedMessage);
    }

    public async Task PublishCalculationRequestAsync(CalculationRequest request)
    {
        await PublishAsync(_settings.RequestChannel, request);
    }

    public async Task PublishCalculationResponseAsync(CalculationResponse response)
    {
        await PublishAsync(_settings.ResponseChannel, response);
    }

    public async Task PublishNotificationAsync(string message, string? userId = null)
    {
        var channel = userId != null 
            ? $"{_settings.NotificationChannel}:{userId}"
            : _settings.NotificationChannel;
        
        var notification = new
        {
            Message = message,
            UserId = userId,
            Timestamp = DateTime.UtcNow
        };

        await PublishAsync(channel, notification);
    }
}