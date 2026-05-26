namespace Smiff.Llm;

public sealed class LlmRateLimitException : Exception
{
    public TimeSpan? RetryAfter { get; }

    public LlmRateLimitException(string message, TimeSpan? retryAfter, Exception inner)
        : base(message, inner)
    {
        RetryAfter = retryAfter;
    }
}
