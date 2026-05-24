using FluentAssertions;
using Smiff.Core;

namespace Smiff.Tests.Core;

public class SessionStoreTests
{
    [Fact]
    public void Current_BeforeInit_Throws()
    {
        var store = new SessionStore();
        var act = () => store.Current;
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Set_ThenCurrent_ReturnsSetSession()
    {
        var store = new SessionStore();
        var session = MakeSession();
        store.Set(session);
        store.Current.Should().BeSameAs(session);
    }

    [Fact]
    public void Set_Twice_Throws()
    {
        var store = new SessionStore();
        store.Set(MakeSession());
        var act = () => store.Set(MakeSession());
        act.Should().Throw<InvalidOperationException>();
    }

    private static Session MakeSession() => Session.FromSubject(new ReviewSubject(
        RepoPath: "/tmp/repo",
        LeftRef: "abc",
        RightRef: "def",
        Source: new SourceMetadata(SourceKind.GitHubPr, "t", "a", 1, null)));
}
