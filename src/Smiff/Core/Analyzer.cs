using System.Text.Json;
using System.Text.Json.Serialization;
using Smiff.Llm;

namespace Smiff.Core;

public interface IAnalyzerLog
{
    void Info(string msg);
    void Warn(string msg);
}

public sealed class Analyzer
{
    private const int MaxTokens = 8192;
    private readonly ILlmClient _llm;
    private readonly IAnalyzerLog _log;

    public Analyzer(ILlmClient llm, IAnalyzerLog log) { _llm = llm; _log = log; }

    public async Task RunAsync(
        Session session, string diff, IDictionary<string, string> files,
        CancellationToken ct = default)
    {
        session.Analysis = new Analysis(AnalysisStatus.Running, new(), null);

        PromptPair prompt;
        try { prompt = AnalyzerPrompt.Build(session.Source, diff, files); }
        catch (PrTooLargeException ex)
        {
            session.Analysis = new Analysis(AnalysisStatus.Failed, new(), ex.Message);
            return;
        }

        _log.Info(BuildPromptLog(session.Source, prompt, diff, files, attempt: 1));

        string raw;
        try { raw = await _llm.CompleteAsync(prompt.System, prompt.User, MaxTokens, ct); }
        catch (Exception ex)
        {
            _log.Warn($"Analyzer LLM call failed: {ex.Message}");
            session.Analysis = new Analysis(AnalysisStatus.Failed, new(), $"LLM call failed: {ex.Message}");
            return;
        }

        if (!TryParse(raw, out var parsed, out var error))
        {
            _log.Warn($"First analyzer JSON parse failed: {error}");
            var retryPrompt = prompt.User + "\n\nYour previous response was not valid JSON. " +
                              "Return ONLY a JSON object matching the schema.";
            _log.Info($"Analyzer retry: user prompt {retryPrompt.Length} chars (+JSON-only nudge)");
            try { raw = await _llm.CompleteAsync(prompt.System, retryPrompt, MaxTokens, ct); }
            catch (Exception ex)
            {
                _log.Warn($"Analyzer LLM retry failed: {ex.Message}");
                session.Analysis = new Analysis(AnalysisStatus.Failed, new(), $"LLM call failed: {ex.Message}");
                return;
            }

            if (!TryParse(raw, out parsed, out error))
            {
                session.Analysis = new Analysis(AnalysisStatus.Failed, new(),
                    $"Analyzer returned unparseable JSON twice. Last error: {error}");
                return;
            }
        }

        var (segments, annotations) = Materialize(parsed!);
        session.Analysis = new Analysis(AnalysisStatus.Done, segments, null);
        session.Annotations.AddRange(annotations);
    }

    private static string BuildPromptLog(
        SourceMetadata source, PromptPair prompt, string diff,
        IDictionary<string, string> files, int attempt)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Analyzer LLM call (attempt {attempt}):");
        sb.AppendLine($"  PR #{source.PrNumber} \"{source.Title}\" by {source.Author}");
        sb.AppendLine($"  system: {prompt.System.Length} chars, user: {prompt.User.Length} chars");
        sb.AppendLine($"  diff: {diff.Length} chars");
        var filesAggregate = files.Sum(f => System.Text.Encoding.UTF8.GetByteCount(f.Value));
        sb.AppendLine($"  files ({files.Count}, {filesAggregate} bytes total):");
        foreach (var (path, content) in files)
            sb.AppendLine($"    {path}: {System.Text.Encoding.UTF8.GetByteCount(content)} bytes");
        sb.AppendLine("  --- system prompt ---");
        sb.AppendLine(prompt.System);
        sb.Append("  --- end system prompt ---");
        return sb.ToString();
    }

    private static bool TryParse(string raw, out RawResponse? parsed, out string error)
    {
        try
        {
            parsed = JsonSerializer.Deserialize<RawResponse>(raw, JsonOptions);
            error = "";
            return parsed is not null && parsed.Segments is not null;
        }
        catch (JsonException ex) { parsed = null; error = ex.Message; return false; }
    }

    private static (List<Segment> Segments, List<Annotation> Annotations) Materialize(
        RawResponse raw)
    {
        var segments = new List<Segment>();
        var annotations = new List<Annotation>();

        foreach (var s in raw.Segments!)
        {
            var segId = Guid.NewGuid();
            var changes = (s.Changes ?? new()).Select(c => new Change(
                Left: ToRegion(c.Left),
                Right: ToRegion(c.Right))).ToList();
            segments.Add(new Segment(segId, s.Title ?? "", s.Description ?? "",
                changes, Thread.Empty()));

            foreach (var a in s.Annotations ?? new())
            {
                var line = a.Kind == "line" ? new AnchorLine(
                    a.File!, ParseSide(a.SideStr), new Range(a.FromLine!.Value, a.ToLine!.Value))
                    : null;
                var segIdForAnno = a.Kind == "pr" ? (Guid?)null : segId;

                var thread = new Thread(Guid.NewGuid(), new List<ThreadMessage>
                {
                    new(Guid.NewGuid(), MessageRole.Assistant, a.Body ?? "",
                        DateTimeOffset.UtcNow)
                });
                annotations.Add(new Annotation(
                    Guid.NewGuid(), segIdForAnno, line, Author.Llm, thread, false));
            }
        }

        return (segments, annotations);
    }

    private static Region? ToRegion(RawSide? side) =>
        side is null ? null
            : new Region(side.File!, new Range(side.FromLine!.Value, side.ToLine!.Value));

    private static Side ParseSide(string? s) =>
        s?.Equals("left", StringComparison.OrdinalIgnoreCase) == true ? Side.Left : Side.Right;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private sealed class RawResponse
    {
        [JsonPropertyName("segments")] public List<RawSegment>? Segments { get; set; }
    }
    private sealed class RawSegment
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public List<RawChange>? Changes { get; set; }
        public List<RawAnnotation>? Annotations { get; set; }
    }
    private sealed class RawChange
    {
        public RawSide? Left { get; set; }
        public RawSide? Right { get; set; }
    }
    private sealed class RawSide
    {
        public string? File { get; set; }
        public int? FromLine { get; set; }
        public int? ToLine { get; set; }
    }
    private sealed class RawAnnotation
    {
        public string? Kind { get; set; }
        public string? File { get; set; }
        [JsonPropertyName("side")] public string? SideStr { get; set; }
        public int? FromLine { get; set; }
        public int? ToLine { get; set; }
        public string? Severity { get; set; }
        public string? Body { get; set; }
    }
}
