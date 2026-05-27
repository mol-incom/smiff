using Smiff.Core;

namespace Smiff.Api;

public static class BlobEndpoint
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/blob", (string @ref, string path, ISourceRepository repo) =>
        {
            // Hard guard against path traversal; a source repository keys by
            // repo-relative tree path, so any traversal characters mean a
            // malformed request.
            if (path.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(path))
                return Results.BadRequest("Invalid path.");

            var content = repo.ReadFile(@ref, path);
            return content is null ? Results.NotFound() : Results.Text(content);
        });
    }
}
