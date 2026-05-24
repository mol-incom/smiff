namespace Smiff.Core;

public sealed class SessionStore
{
    private Session? _session;

    public Session Current =>
        _session ?? throw new InvalidOperationException("Session not initialised.");

    public void Set(Session session)
    {
        if (_session is not null)
            throw new InvalidOperationException("Session already set.");
        _session = session;
    }
}
