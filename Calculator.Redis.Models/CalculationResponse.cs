namespace Calculator.Redis.Models;

public class CalculationResponse
{
    public string Id { get; set; } = string.Empty;
    public double Value1 { get; set; }
    public double Value2 { get; set; }
    public OperationType Operation { get; set; }
    public double Result { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public bool FromCache { get; set; }
    public DateTime? CachedTime { get; set; }
    public bool IsSuccess { get; set; } = true;
    public string ErrorMessage { get; set; } = string.Empty;
    
    // Legacy properties for backward compatibility
    public DateTime ProcessedTime { get => Timestamp; set => Timestamp = value; }
}