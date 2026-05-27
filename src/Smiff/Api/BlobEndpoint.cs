using Smiff.Core;

namespace Smiff.Api;

public static class BlobEndpoint
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/blob",
            (string @ref, string path, ISourceRepository repo) => Read(repo, @ref, path));
    }

    // Pure handler, extracted so the render seam can be tested without a web
    // host (and without git). Hard guard against path traversal; a source
    // repository keys by repo-relative tree path, so any traversal characters
    // mean a malformed request.
    internal static IResult Read(ISourceRepository repo, string @ref, string path)
    {
        if (path.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(path))
            return TypedResults.BadRequest("Invalid path.");

        var content = repo.ReadFile(@ref, path);
        if (content is null) return TypedResults.NotFound();
        return TypedResults.Text(content);
    }
}
