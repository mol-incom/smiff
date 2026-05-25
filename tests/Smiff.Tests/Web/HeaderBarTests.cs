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
}
