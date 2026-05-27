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

    // The change block must always render a *diff* across the two refs, even
    // when the analysis recorded only one side's region — otherwise added or
    // removed lines show as a plain full-file editor. renderDiff args are
    // (elementId, leftRef, leftPath, rightRef, rightPath).

    [Fact]
    public void TwoSidedChange_InvokesRenderDiff_WithEachPath()
    {
        var change = new Change(
            Left: new Region("foo.cs", new CoreRange(1, 10)),
            Right: new Region("foo.cs", new CoreRange(1, 11)));
        Render<ChangeBlock>(p => p.Add(c => c.Change, change));

        var inv = JSInterop.VerifyInvoke("smiffMonaco.renderDiff");
        inv.Arguments.Should().Equal(inv.Arguments[0], "left-sha", "foo.cs", "right-sha", "foo.cs");
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "smiffMonaco.renderSingle");
    }

    [Fact]
    public void RightOnlyChange_StillInvokesRenderDiff_FallingBackToRightPath()
    {
        var change = new Change(
            Left: null,
            Right: new Region("added.cs", new CoreRange(79, 84)));
        Render<ChangeBlock>(p => p.Add(c => c.Change, change));

        var inv = JSInterop.VerifyInvoke("smiffMonaco.renderDiff");
        inv.Arguments.Should().Equal(inv.Arguments[0], "left-sha", "added.cs", "right-sha", "added.cs");
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "smiffMonaco.renderSingle");
    }

    [Fact]
    public void LeftOnlyChange_StillInvokesRenderDiff_FallingBackToLeftPath()
    {
        var change = new Change(
            Left: new Region("removed.cs", new CoreRange(5, 12)),
            Right: null);
        Render<ChangeBlock>(p => p.Add(c => c.Change, change));

        var inv = JSInterop.VerifyInvoke("smiffMonaco.renderDiff");
        inv.Arguments.Should().Equal(inv.Arguments[0], "left-sha", "removed.cs", "right-sha", "removed.cs");
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "smiffMonaco.renderSingle");
    }

    [Fact]
    public void RenamedChange_InvokesRenderDiff_WithDistinctPaths()
    {
        var change = new Change(
            Left: new Region("before.cs", new CoreRange(1, 5)),
            Right: new Region("after.cs", new CoreRange(1, 6)));
        Render<ChangeBlock>(p => p.Add(c => c.Change, change));

        var inv = JSInterop.VerifyInvoke("smiffMonaco.renderDiff");
        inv.Arguments.Should().Equal(inv.Arguments[0], "left-sha", "before.cs", "right-sha", "after.cs");
    }
}
