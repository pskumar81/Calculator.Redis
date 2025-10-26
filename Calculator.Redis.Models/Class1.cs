namespace Calculator.Redis.Models;

public enum OperationType
{
    Add,
    Subtract,
    Multiply,
    Divide
}

public class CacheItem<T>
{
    public T Data { get; set; } = default!;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public TimeSpan? ExpiresIn { get; set; }
    public bool IsExpired => ExpiresIn.HasValue && DateTime.UtcNow > CreatedAt.Add(ExpiresIn.Value);
}
