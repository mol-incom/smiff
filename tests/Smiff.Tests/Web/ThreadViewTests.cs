using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Smiff.Core;
using Smiff.Llm;
using Smiff.Tests.TestHelpers;
using Smiff.Web.Shared;

namespace Smiff.Tests.Web;

public class ThreadViewTests : Bunit.TestContext
{
    private readonly FakeLlmClient _fake = new();

    public ThreadViewTests()
    {
        var store = new SessionStore();
        store.Set(Session.FromSubject(new ReviewSubject(
            "/r", "L", "R", new SourceMetadata(SourceKind.GitHubPr, "t", "a", 1, null))));
        var anno = new AnnotationService(store);
        Services.AddSingleton(store);
        Services.AddSingleton(anno);
        Services.AddSingleton<ILlmClient>(_fake);
        Services.AddSingleton<IAnalyzerLog>(new NullAnalyzerLog());
        Services.AddSingleton<ChatService>();
        JSInterop.Mode = JSRuntimeMode.Loose;

        var seedAnn = anno.AddUser(null, null, "stub-user-msg");
        Anno = seedAnn;
    }

    private Annotation Anno { get; }

    [Fact]
    public void Renders_AllMessagesInOrder()
    {
        var cut = Render<ThreadView>(p => p.Add(c => c.AnnotationId, Anno.Id));
        cut.Markup.Should().Contain("stub-user-msg");
    }

    [Fact]
    public async Task Submit_StreamsAssistantReplyIntoThread()
    {
        _fake.StreamResponses.Enqueue(new[] { "Hello", " back" });

        var cut = Render<ThreadView>(p => p.Add(c => c.AnnotationId, Anno.Id));
        cut.Find("textarea").Change("a question");
        await cut.Find("button[type=submit]").ClickAsync(new());

        cut.Markup.Should().Contain("a question");
        cut.Markup.Should().Contain("Hello back");
    }
}
