using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Smiff.Core;
using Smiff.Web.Shared;
using CoreRange = Smiff.Core.Range;

namespace Smiff.Tests.Web;

public class ChangeBlockTests : Bunit.TestContext
{
    public ChangeBlockTests()
    {
        Services.AddSingleton<SessionStore>(_ =>
        {
            var s = new SessionStore();
            s.Set(Session.FromSubject(new ReviewSubject(
                "/r", "left-sha", "right-sha",
                new SourceMetadata(SourceKind.GitHubPr, "t", "a", 1, null))));
            return s;
        });
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void TwoSidedChange_RendersDiffMountPoint()
    {
        var change = new Change(
            Left: new Region("foo.cs", new CoreRange(1, 10)),
            Right: new Region("foo.cs", new CoreRange(1, 11)));
        var cut = Render<ChangeBlock>(p => p.Add(c => c.Change, change));

        cut.Markup.Should().Contain("foo.cs:1–10");
        cut.Markup.Should().Contain("foo.cs:1–11");
        cut.Find(".change-block .monaco-mount").Should().NotBeNull();
    }

    [Fact]
    public void RightOnly_RendersAdditionLabel()
    {
        var change = new Change(
            Left: null,
            Right: new Region("new.cs", new CoreRange(1, 5)));
        var cut = Render<ChangeBlock>(p => p.Add(c => c.Change, change));

        cut.Markup.Should().Contain("Added");
        cut.Markup.Should().Contain("new.cs:1–5");
    }
}
