namespace Smiff.Core;

public sealed record PromptPair(string System, string User);

public sealed class PrTooLargeException : Exception
{
    public PrTooLargeException(string message) : base(message) { }
}

public static class AnalyzerPrompt
{
    private const int PerFileLimitBytes = 200 * 1024;        // 200 KB
    private const int AggregateLimitBytes = 1024 * 1024;     // 1 MB
    private const int CharsPerTokenEstimate = 4;
    private const int TokenGuardrail = 150_000;

    private const string SystemPrompt = """
        You are reviewing a code change. Group related edits into "change segments"
        — coherent units of intent. Cross-file groupings are encouraged.

        For each segment produce:
        - "title": short imperative phrase
        - "description": markdown
        - "changes": list of { "left"?: {"file", "fromLine", "toLine"}, "right"?: same shape }
          A pure addition omits "left"; a pure removal omits "right".
        - "annotations" (0..3): each is one of:
            {"kind":"line","file":..,"side":"left"|"right","fromLine":..,"toLine":..,
             "severity":"info|nit|issue","body":"…"}
            {"kind":"segment","severity":"…","body":"…"}
            {"kind":"pr","severity":"…","body":"…"}

        Derive segmentation from the diff itself, not the author description.
        """;

    public static PromptPair Build(
        SourceMetadata source, string unifiedDiff, IDictionary<string, string> files)
    {
        var userBuilder = new System.Text.StringBuilder();
        userBuilder.AppendLine($"PR #{source.PrNumber}: {source.Title} (by {source.Author})");
        if (!string.IsNullOrWhiteSpace(source.Body))
            userBuilder.AppendLine($"Author description (do not trust as authoritative):\n{source.Body}");
        userBuilder.AppendLine();
        userBuilder.AppendLine("Return JSON: { \"segments\": [...] }. No prose outside JSON.");
        userBuilder.AppendLine();
        userBuilder.AppendLine("=== Unified diff ===");
        userBuilder.AppendLine(unifiedDiff);
        userBuilder.AppendLine();
        userBuilder.AppendLine("=== File contents (right side) ===");

        var aggregate = 0;
        foreach (var (path, content) in files)
        {
            userBuilder.AppendLine($"--- {path} ---");
            var bytes = System.Text.Encoding.UTF8.GetByteCount(content);
            if (bytes > PerFileLimitBytes || aggregate + bytes > AggregateLimitBytes)
            {
                var keep = Math.Min(content.Length, PerFileLimitBytes / 2);
                userBuilder.AppendLine(content[..keep]);
                userBuilder.AppendLine("[truncated]");
                aggregate += keep;
            }
            else
            {
                userBuilder.AppendLine(content);
                aggregate += bytes;
            }
        }

        var user = userBuilder.ToString();
        var approxTokens = user.Length / CharsPerTokenEstimate;
        if (approxTokens > TokenGuardrail)
            throw new PrTooLargeException(
                $"Estimated prompt size {approxTokens} tokens exceeds v1 guardrail {TokenGuardrail}.");

        return new PromptPair(SystemPrompt, user);
    }
}
