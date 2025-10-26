namespace Calculator.Redis.Models;

public class CalculationResponse
{
    public Guid Id { get; set; }
    public double Result { get; set; }
    public string Operation { get; set; } = string.Empty;
    public bool IsSuccess { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public DateTime ProcessedTime { get; set; } = DateTime.UtcNow;
    public DateTime? CachedTime { get; set; }
    public bool FromCache { get; set; }
}