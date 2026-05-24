using FluentAssertions;
using Smiff.Core;
using Smiff.Llm;
using Smiff.Tests.TestHelpers;

namespace Smiff.Tests.Core;

public class AnalyzerTests
{
    private const string ValidJson = """
    {
      "segments": [
        {
          "title": "Add Theme field",
          "description": "Adds Theme to UserConfig and propagates it.",
          "changes": [
            { "right": { "file": "config.go", "fromLine": 14, "toLine": 16 } }
          ],
          "annotations": [
            { "kind": "line", "file": "config.go", "side": "right",
              "fromLine": 15, "toLine": 15, "severity": "nit", "body": "Default \"\"?" }
          ]
        }
      ]
    }
    """;

    [Fact]
    public async Task Run_ParsesValidJson_StoresSegmentsAndAnnotations()
    {
        var session = MakeSession();
        var fake = new FakeAnthropicClient();
        fake.CompletionResponses.Enqueue(ValidJson);

        var analyzer = new Analyzer(fake, new InProcessLog());
        await analyzer.RunAsync(session, "diff text", new Dictionary<string, string> { ["config.go"] = "..." });

        session.Analysis.Status.Should().Be(AnalysisStatus.Done);
        session.Analysis.Segments.Should().HaveCount(1);
        session.Analysis.Segments[0].Title.Should().Be("Add Theme field");
        session.Analysis.Segments[0].Changes[0].Right!.File.Should().Be("config.go");
        session.Annotations.Should().HaveCount(1);
        session.Annotations[0].Line!.File.Should().Be("config.go");
        session.Annotations[0].Line.Side.Should().Be(Side.Right);
    }

    [Fact]
    public async Task Run_FirstJsonInvalid_RetriesOnce()
    {
        var session = MakeSession();
        var fake = new FakeAnthropicClient();
        fake.CompletionResponses.Enqueue("not json");
        fake.CompletionResponses.Enqueue(ValidJson);

        var analyzer = new Analyzer(fake, new InProcessLog());
        await analyzer.RunAsync(session, "diff", new Dictionary<string, string>());

        fake.CompleteCalls.Should().HaveCount(2);
        session.Analysis.Status.Should().Be(AnalysisStatus.Done);
    }

    [Fact]
    public async Task Run_BothAttemptsFail_LeavesSessionFailed()
    {
        var session = MakeSession();
        var fake = new FakeAnthropicClient();
        fake.CompletionResponses.Enqueue("garbage");
        fake.CompletionResponses.Enqueue("still garbage");

        var analyzer = new Analyzer(fake, new InProcessLog());
        await analyzer.RunAsync(session, "diff", new Dictionary<string, string>());

        session.Analysis.Status.Should().Be(AnalysisStatus.Failed);
        session.Analysis.Error.Should().NotBeNullOrEmpty();
    }

    private static Session MakeSession() => Session.FromSubject(new ReviewSubject(
        "/repo", "aaa", "bbb",
        new SourceMetadata(SourceKind.GitHubPr, "T", "a", 1, null)));

    private sealed class InProcessLog : IAnalyzerLog
    {
        public List<string> Lines { get; } = new();
        public void Info(string msg) => Lines.Add($"INFO {msg}");
        public void Warn(string msg) => Lines.Add($"WARN {msg}");
    }
}
