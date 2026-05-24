using FluentAssertions;
using Smiff.Core;

namespace Smiff.Tests.Core;

public class AnnotationServiceTests
{
    [Fact]
    public void AddUserAnnotation_AddsToSession()
    {
        var session = MakeSession();
        var svc = new AnnotationService(MakeStore(session));

        var added = svc.AddUser(segmentId: null, line: null, body: "PR-level user thought");

        session.Annotations.Should().ContainSingle().Which.Id.Should().Be(added.Id);
        added.Author.Should().Be(Author.User);
        added.Thread.Messages.Should().ContainSingle()
            .Which.Role.Should().Be(MessageRole.User);
    }

    [Fact]
    public void AppendUserMessage_AddsToExistingThread()
    {
        var session = MakeSession();
        var svc = new AnnotationService(MakeStore(session));
        var ann = svc.AddUser(null, null, "first");

        svc.AppendUserMessage(ann.Id, "reply");

        session.Annotations[0].Thread.Messages.Should().HaveCount(2);
        session.Annotations[0].Thread.Messages[1].Content.Should().Be("reply");
    }

    [Fact]
    public void AppendAssistantMessage_AddsAssistantTurn()
    {
        var session = MakeSession();
        var svc = new AnnotationService(MakeStore(session));
        var ann = svc.AddUser(null, null, "Q");

        svc.AppendAssistantMessage(ann.Id, "A");

        session.Annotations[0].Thread.Messages[1].Role.Should().Be(MessageRole.Assistant);
        session.Annotations[0].Thread.Messages[1].Content.Should().Be("A");
    }

    [Fact]
    public void GetAnnotationsForSegment_FiltersBySegmentId()
    {
        var session = MakeSession();
        var seg1 = Guid.NewGuid(); var seg2 = Guid.NewGuid();
        var svc = new AnnotationService(MakeStore(session));
        svc.AddUser(seg1, null, "s1");
        svc.AddUser(seg2, null, "s2");
        svc.AddUser(null, null, "pr-level");

        svc.ForSegment(seg1).Should().ContainSingle();
        svc.ForSegment(seg2).Should().ContainSingle();
        svc.PrLevel().Should().ContainSingle();
    }

    private static Session MakeSession() => Session.FromSubject(new ReviewSubject(
        "/r", "a", "b", new SourceMetadata(SourceKind.GitHubPr, "T", "u", 1, null)));

    private static SessionStore MakeStore(Session s)
    {
        var store = new SessionStore();
        store.Set(s);
        return store;
    }
}
