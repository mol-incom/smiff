namespace Smiff.Core;

public sealed class AnnotationService
{
    private readonly SessionStore _store;

    public AnnotationService(SessionStore store) => _store = store;

    public Annotation AddUser(Guid? segmentId, AnchorLine? line, string body)
    {
        var thread = new Thread(Guid.NewGuid(), new List<ThreadMessage>
        {
            new(Guid.NewGuid(), MessageRole.User, body, DateTimeOffset.UtcNow)
        });
        var ann = new Annotation(
            Guid.NewGuid(), segmentId, line, Author.User, thread, false);
        _store.Current.Annotations.Add(ann);
        return ann;
    }

    public void AppendUserMessage(Guid annotationId, string body) =>
        AppendMessage(annotationId, MessageRole.User, body);

    public void AppendAssistantMessage(Guid annotationId, string body) =>
        AppendMessage(annotationId, MessageRole.Assistant, body);

    private void AppendMessage(Guid annotationId, MessageRole role, string body)
    {
        var ann = Find(annotationId);
        ann.Thread.Messages.Add(new ThreadMessage(
            Guid.NewGuid(), role, body, DateTimeOffset.UtcNow));
    }

    public IReadOnlyList<Annotation> ForSegment(Guid segmentId) =>
        _store.Current.Annotations.Where(a => a.SegmentId == segmentId).ToList();

    public IReadOnlyList<Annotation> PrLevel() =>
        _store.Current.Annotations
            .Where(a => a.SegmentId is null && a.Line is null).ToList();

    public Annotation Find(Guid id) =>
        _store.Current.Annotations.First(a => a.Id == id);

    /// <summary>Registers an annotation in the store if it is not already present.</summary>
    public void EnsureRegistered(Annotation annotation)
    {
        if (!_store.Current.Annotations.Any(a => a.Id == annotation.Id))
            _store.Current.Annotations.Add(annotation);
    }
}
