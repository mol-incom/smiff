using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Smiff.Core;
using Smiff.Llm;
using Smiff.Tests.TestHelpers;
using Smiff.Web.Shared;
using CoreThread = Smiff.Core.Thread;
using CoreRange = Smiff.Core.Range;

namespace Smiff.Tests.Web;

public class SegmentSectionTests : Bunit.TestContext
{
    public SegmentSectionTests()
    {
        var store = new SessionStore();
        store.Set(Session.FromSubject(new ReviewSubject(
            "/r", "L", "R", new SourceMetadata(SourceKind.GitHubPr, "t", "a", 1, null))));
        Services.AddSingleton(store);
        Services.AddSingleton(new AnnotationService(store));
        Services.AddSingleton<ILlmClient>(new FakeLlmClient());
        Services.AddSingleton<IAnalyzerLog>(new NullAnalyzerLog());
        Services.AddSingleton<ChatService>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Renders_TitleAndDescription()
    {
        var seg = new Segment(
            Guid.NewGuid(), "Add Theme field", "Adds **Theme** to UserConfig.",
            new List<Change>(), CoreThread.Empty());

        var cut = Render<SegmentSection>(p => p.Add(c => c.Segment, seg));
        cut.Markup.Should().Contain("Add Theme field");
        cut.Markup.Should().Contain("<strong>Theme</strong>");  // markdown rendered
    }

    [Fact]
    public void Renders_OneChangeBlockPerChange()
    {
        var seg = new Segment(
            Guid.NewGuid(), "T", "D",
            new List<Change>
            {
                new(new Region("a.cs", new CoreRange(1, 1)), new Region("a.cs", new CoreRange(1, 1))),
                new(null, new Region("b.cs", new CoreRange(1, 1))),
            },
            CoreThread.Empty());

        var cut = Render<SegmentSection>(p => p.Add(c => c.Segment, seg));
        cut.FindAll(".change-block").Should().HaveCount(2);
    }
}
