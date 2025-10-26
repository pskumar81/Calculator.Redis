using Calculator.Redis.API.HealthChecks;
using Calculator.Redis.API.Middleware;
using Calculator.Redis.Infrastructure.Configuration;
using Calculator.Redis.Infrastructure.Interfaces;
using Calculator.Redis.Infrastructure.Services;
using Calculator.Redis.Cache.Services;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { 
        Title = "Calculator.Redis API", 
        Version = "v1",
        Description = "A calculator API demonstrating Redis caching, pub/sub, distributed locking, and rate limiting patterns"
    });
});

// Configure Redis settings
builder.Services.Configure<RedisSettings>(
    builder.Configuration.GetSection(RedisSettings.SectionName));

// Configure Redis connection
var redisSettings = builder.Configuration.GetSection(RedisSettings.SectionName).Get<RedisSettings>() 
    ?? new RedisSettings();

builder.Services.AddSingleton<IConnectionMultiplexer>(provider =>
{
    var connectionString = redisSettings.ConnectionString;
    return ConnectionMultiplexer.Connect(connectionString);
});

// Register Redis services
builder.Services.AddSingleton<IRedisCacheService, RedisCacheService>();
builder.Services.AddSingleton<IRedisPublisher, RedisPublisher>();
builder.Services.AddSingleton<IRedisSubscriber, RedisSubscriber>();
builder.Services.AddSingleton<IRedisLockManager, RedisLockManager>();
builder.Services.AddSingleton<IRedisRateLimiter, RedisRateLimiter>();

// Add health checks
builder.Services.AddHealthChecks()
    .AddCheck<RedisHealthCheck>("redis", HealthStatus.Unhealthy, tags: new[] { "redis", "cache" });

// Add CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// Add logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Calculator.Redis API v1");
        c.RoutePrefix = string.Empty; // Serve Swagger at root
    });
}

app.UseHttpsRedirection();

app.UseCors();

// Add rate limiting middleware
app.UseMiddleware<RateLimitingMiddleware>();

app.UseAuthorization();

// Add health check endpoints
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var response = new
        {
            status = report.Status.ToString(),
            duration = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                duration = e.Value.Duration.TotalMilliseconds,
                data = e.Value.Data,
                description = e.Value.Description,
                exception = e.Value.Exception?.Message
            })
        };
        await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(response));
    }
});

app.MapHealthChecks("/health/ready");
app.MapHealthChecks("/health/live");

app.MapControllers();

// Test Redis connection on startup
try
{
    var connectionMultiplexer = app.Services.GetRequiredService<IConnectionMultiplexer>();
    var database = connectionMultiplexer.GetDatabase();
    await database.PingAsync();
    app.Logger.LogInformation("Redis connection established successfully");
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Failed to connect to Redis");
}

app.Run();
