namespace Calculator.Redis.Models;

public class CalculationRequest
{
    public string? Id { get; set; }
    public double Value1 { get; set; }
    public double Value2 { get; set; }
    public OperationType Operation { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string? UserId { get; set; }
    
    // Legacy properties for backward compatibility
    public double FirstNumber { get => Value1; set => Value1 = value; }
    public double SecondNumber { get => Value2; set => Value2 = value; }
    public DateTime RequestTime { get => Timestamp; set => Timestamp = value; }
}