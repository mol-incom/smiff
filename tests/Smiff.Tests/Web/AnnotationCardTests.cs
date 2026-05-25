using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Smiff.Core;
using Smiff.Llm;
using Smiff.Tests.TestHelpers;
using Smiff.Web.Shared;
using CoreThread = Smiff.Core.Thread;

namespace Smiff.Tests.Web;

public class AnnotationCardTests : Bunit.TestContext
{
    private readonly Session _session;

    public AnnotationCardTests()
    {
        var store = new SessionStore();
        _session = Session.FromSubject(new ReviewSubject(
            "/r", "L", "R", new SourceMetadata(SourceKind.GitHubPr, "t", "a", 1, null)));
        store.Set(_session);
        Services.AddSingleton(store);
        Services.AddSingleton(new AnnotationService(store));
        Services.AddSingleton<ILlmClient>(new FakeLlmClient());
        Services.AddSingleton<IAnalyzerLog>(new NullAnalyzerLog());
        Services.AddSingleton<ChatService>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Renders_LineAnchor_ShowsFileAndLine()
    {
        var ann = new Annotation(
            Id: Guid.NewGuid(),
            SegmentId: null,
            Line: new AnchorLine("foo.cs", Side.Right, new Smiff.Core.Range(15, 15)),
            Author: Author.Llm,
            Thread: new CoreThread(Guid.NewGuid(), new List<ThreadMessage>
            {
                new(Guid.NewGuid(), MessageRole.Assistant, "Hmm.", DateTimeOffset.UtcNow)
            }),
            MarkedForExport: false);
        _session.Annotations.Add(ann);

        var cut = Render<AnnotationCard>(p => p.Add(c => c.Annotation, ann));

        cut.Markup.Should().Contain("foo.cs:15");
        cut.Markup.Should().Contain("Hmm.");
    }

    [Fact]
    public void Renders_SegmentAnchor_NoFileLabel()
    {
        var ann = new Annotation(
            Guid.NewGuid(), SegmentId: Guid.NewGuid(), Line: null, Author.Llm,
            new CoreThread(Guid.NewGuid(), new List<ThreadMessage>
            {
                new(Guid.NewGuid(), MessageRole.Assistant, "Segment-level note", DateTimeOffset.UtcNow)
            }),
            false);
        _session.Annotations.Add(ann);

        var cut = Render<AnnotationCard>(p => p.Add(c => c.Annotation, ann));
        cut.Markup.Should().Contain("Segment-level note");
        cut.Markup.Should().NotContain(":15");
    }
}
