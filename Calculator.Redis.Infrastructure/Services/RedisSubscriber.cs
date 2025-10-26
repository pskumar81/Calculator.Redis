using System.Text.Json;
using Calculator.Redis.Infrastructure.Configuration;
using Calculator.Redis.Infrastructure.Interfaces;
using Calculator.Redis.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Calculator.Redis.Infrastructure.Services;

/// <summary>
/// Redis subscriber service implementation
/// </summary>
public class RedisSubscriber : IRedisSubscriber, IDisposable
{
    private readonly ISubscriber _subscriber;
    private readonly RedisSettings _settings;
    private readonly ILogger<RedisSubscriber> _logger;
    private readonly List<IDisposable> _subscriptions = new();

    public RedisSubscriber(
        IConnectionMultiplexer connectionMultiplexer, 
        IOptions<RedisSettings> settings,
        ILogger<RedisSubscriber> logger)
    {
        _subscriber = connectionMultiplexer.GetSubscriber();
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task SubscribeAsync<T>(string channel, Func<T, Task> handler) where T : class
    {
        await _subscriber.SubscribeAsync(RedisChannel.Literal(channel), async (ch, message) =>
        {
            try
            {
                if (!message.HasValue) return;
                
                var deserializedMessage = JsonSerializer.Deserialize<T>(message!);
                if (deserializedMessage != null)
                {
                    await handler(deserializedMessage);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing message from channel {Channel}", channel);
            }
        });
    }

    public async Task SubscribeToCalculationRequestsAsync(Func<CalculationRequest, Task> handler)
    {
        await SubscribeAsync(_settings.RequestChannel, handler);
        _logger.LogInformation("Subscribed to calculation requests on channel {Channel}", _settings.RequestChannel);
    }

    public async Task SubscribeToCalculationResponsesAsync(Func<CalculationResponse, Task> handler)
    {
        await SubscribeAsync(_settings.ResponseChannel, handler);
        _logger.LogInformation("Subscribed to calculation responses on channel {Channel}", _settings.ResponseChannel);
    }

    public async Task SubscribeToNotificationsAsync(Func<string, Task> handler, string? userId = null)
    {
        var channel = userId != null 
            ? $"{_settings.NotificationChannel}:{userId}"
            : _settings.NotificationChannel;

        await SubscribeAsync<object>(channel, async notification =>
        {
            var message = JsonSerializer.Serialize(notification);
            await handler(message);
        });

        _logger.LogInformation("Subscribed to notifications on channel {Channel}", channel);
    }

    public async Task UnsubscribeAsync(string channel)
    {
        await _subscriber.UnsubscribeAsync(RedisChannel.Literal(channel));
        _logger.LogInformation("Unsubscribed from channel {Channel}", channel);
    }

    public async Task UnsubscribeAllAsync()
    {
        await _subscriber.UnsubscribeAllAsync();
        _subscriptions.Clear();
        _logger.LogInformation("Unsubscribed from all channels");
    }

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
        _subscriptions.Clear();
    }
}