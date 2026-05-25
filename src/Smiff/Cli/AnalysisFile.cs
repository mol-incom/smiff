using System.Text.Json;
using System.Text.Json.Serialization;
using Smiff.Core;

namespace Smiff.Cli;

public sealed record AnalysisFile(
    int Version,
    ReviewSubject Subject,
    Analysis Analysis,
    List<Annotation> Annotations);

public static class AnalysisFileIo
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static async Task SaveAsync(string path, AnalysisFile file, CancellationToken ct = default)
    {
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, file, Options, ct);
    }

    public static async Task<AnalysisFile> LoadAsync(string path, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(path);
        var file = await JsonSerializer.DeserializeAsync<AnalysisFile>(stream, Options, ct)
            ?? throw new InvalidOperationException($"Failed to deserialize {path}.");
        return file;
    }

    public static AnalysisFile FromSession(Session session) => new(
        Version: CurrentVersion,
        Subject: new ReviewSubject(session.RepoPath, session.LeftRef, session.RightRef, session.Source),
        Analysis: session.Analysis,
        Annotations: session.Annotations.ToList());

    public static Session ToSession(AnalysisFile file)
    {
        var session = Session.FromSubject(file.Subject);
        session.Analysis = file.Analysis;
        session.Annotations.AddRange(file.Annotations);
        return session;
    }

    public static string DefaultFilename(int prNumber, DateTimeOffset now) =>
        $"smiff-pr{prNumber}-{now:yyyyMMdd-HHmmss}.json";
}
