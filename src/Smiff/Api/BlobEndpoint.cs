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
    // host (and without git). Path safety (refusing refs/paths that resolve
    // outside the store) is the source repository's responsibility — see
    // ISourceRepository.ReadFile — so the endpoint is a storage-agnostic
    // pass-through: a traversal attempt is simply a miss (404), never a leak.
    internal static IResult Read(ISourceRepository repo, string @ref, string path)
    {
        var content = repo.ReadFile(@ref, path);
        if (content is null) return TypedResults.NotFound();
        return TypedResults.Text(content);
    }
}
