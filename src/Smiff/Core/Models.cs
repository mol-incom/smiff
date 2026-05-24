namespace Smiff.Core;

public enum AnalysisStatus { Pending, Running, Done, Failed }
public enum Side { Left, Right }
public enum Author { Llm, User }
public enum MessageRole { User, Assistant }
public enum SourceKind { GitHubPr }

public sealed record Range(int FromLine, int ToLine);

public sealed record Region(string File, Range LineRange);

public sealed record Change(Region? Left, Region? Right);

public sealed record AnchorLine(string File, Side Side, Range LineRange);

public sealed record ThreadMessage(
    Guid Id,
    MessageRole Role,
    string Content,
    DateTimeOffset CreatedAt);

public sealed record Thread(Guid Id, List<ThreadMessage> Messages)
{
    public static Thread Empty() => new(Guid.NewGuid(), new List<ThreadMessage>());
}

public sealed record Segment(
    Guid Id,
    string Title,
    string Description,
    List<Change> Changes,
    Thread SegmentThread);

public sealed record Annotation(
    Guid Id,
    Guid? SegmentId,
    AnchorLine? Line,
    Author Author,
    Thread Thread,
    bool MarkedForExport);

public sealed record Analysis(
    AnalysisStatus Status,
    List<Segment> Segments,
    string? Error)
{
    public static Analysis Pending() => new(AnalysisStatus.Pending, new(), null);
}

public sealed record SourceMetadata(
    SourceKind Kind,
    string Title,
    string Author,
    int? PrNumber,
    string? Body);

public sealed record ReviewSubject(
    string RepoPath,
    string LeftRef,
    string RightRef,
    SourceMetadata Source);

public sealed class Session
{
    public required Guid Id { get; init; }
    public required string RepoPath { get; init; }
    public required string LeftRef { get; init; }
    public required string RightRef { get; init; }
    public required SourceMetadata Source { get; init; }
    public Analysis Analysis { get; set; } = Analysis.Pending();
    public List<Annotation> Annotations { get; } = new();

    public static Session FromSubject(ReviewSubject subject) => new()
    {
        Id = Guid.NewGuid(),
        RepoPath = subject.RepoPath,
        LeftRef = subject.LeftRef,
        RightRef = subject.RightRef,
        Source = subject.Source,
    };
}
