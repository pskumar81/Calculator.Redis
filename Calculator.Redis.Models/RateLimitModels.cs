namespace Calculator.Redis.Models;

/// <summary>
/// Current rate limit status
/// </summary>
public class RateLimitStatus
{
    /// <summary>
    /// Maximum number of requests allowed in the time window
    /// </summary>
    public int Limit { get; set; }

    /// <summary>
    /// Current number of requests in the time window
    /// </summary>
    public int Current { get; set; }

    /// <summary>
    /// Number of requests remaining in the time window
    /// </summary>
    public int Remaining { get; set; }

    /// <summary>
    /// Time when the rate limit window resets
    /// </summary>
    public DateTimeOffset ResetTime { get; set; }
}