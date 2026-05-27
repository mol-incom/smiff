using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Smiff.Core;
using Smiff.Llm;
using Smiff.Tests.TestHelpers;
using Smiff.Web.Shared;

namespace Smiff.Tests.Web;

public class HeaderBarTests : Bunit.TestContext
{
    public HeaderBarTests()
    {
        var store = new SessionStore();
        store.Set(Session.FromSubject(new ReviewSubject(
            "/r", "abcdef1234567890", "fedcba0987654321",
            new SourceMetadata(SourceKind.GitHubPr, "Add prefs", "alice", 1234, null))));
        Services.AddSingleton(store);
        Services.AddSingleton(new AnnotationService(store));
        Services.AddSingleton<ILlmClient>(new FakeLlmClient());
        Services.AddSingleton<IAnalyzerLog>(new NullAnalyzerLog());
        Services.AddSingleton<ChatService>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Renders_PrNumberAndTitleAndAuthor()
    {
        var cut = Render<HeaderBar>();
        cut.Markup.Should().Contain("#1234");
        cut.Markup.Should().Contain("Add prefs");
        cut.Markup.Should().Contain("alice");
    }

    [Fact]
    public void ClickingPrThreadButton_RevealsThread()
    {
        var cut = Render<HeaderBar>();
        cut.Markup.Should().NotContain("pr-thread-panel");
        cut.Find(".pr-thread-btn").Click();
        cut.Markup.Should().Contain("pr-thread-panel");
    }

    [Fact]
    public void LongRefs_AreTruncatedToEightChars()
    {
        var cut = Render<HeaderBar>();
        cut.Find("code").TextContent.Should().Contain("abcdef12").And.Contain("fedcba09");
    }

    // A --source-dir render uses short human-readable refs (e.g. "left"/"right").
    // The header must show them whole, not throw indexing past the end.
    [Fact]
    public void ShortRefs_RenderWhole_WithoutThrowing()
    {
        // Override the long-ref store from the ctor (SessionStore is one-shot,
        // so re-register rather than re-Set); last registration wins on resolve.
        var store = new SessionStore();
        store.Set(Session.FromSubject(new ReviewSubject(
            "/r", "left", "right",
            new SourceMetadata(SourceKind.GitHubPr, "t", "a", 1, null))));
        Services.AddSingleton(store);
        Services.AddSingleton(new AnnotationService(store));

        var cut = Render<HeaderBar>();
        cut.Find("code").TextContent.Should().Contain("left").And.Contain("right");
    }
}
