namespace Smiff.Core;

public sealed class SessionStore
{
    private Session? _session;

    public Session Current =>
        _session ?? throw new InvalidOperationException("Session not initialised.");

    public bool HasSession => _session is not null;

    public void Set(Session session)
    {
        if (_session is not null)
            throw new InvalidOperationException("Session already set.");
        _session = session;
    }
}
