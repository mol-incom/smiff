using FluentAssertions;
using Microsoft.AspNetCore.Http.HttpResults;
using Smiff.Api;
using Smiff.Core;

namespace Smiff.Tests.Api;

public class BlobEndpointTests
{
    private static DiskSourceRepository RepoWith(string root, string @ref, string path, string content)
    {
        var full = Path.Combine(root, @ref, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return new DiskSourceRepository(root);
    }

    [Fact]
    public void Read_KnownFile_ReturnsTextContent()
    {
        var root = Directory.CreateTempSubdirectory("smiff-blob-").FullName;
        try
        {
            var repo = RepoWith(root, "right", "a.txt", "hello world");

            BlobEndpoint.Read(repo, "right", "a.txt")
                .Should().BeOfType<ContentHttpResult>()
                .Which.ResponseContent.Should().Be("hello world");
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Read_MissingFile_ReturnsNotFound()
    {
        var root = Directory.CreateTempSubdirectory("smiff-blob-").FullName;
        try
        {
            BlobEndpoint.Read(new DiskSourceRepository(root), "right", "missing.txt")
                .Should().BeOfType<NotFound>();
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Read_TraversalPath_IsNotServed()
    {
        // The endpoint no longer guards paths itself; the source repository
        // refuses to resolve outside its root, so a traversal attempt aimed at
        // a real out-of-root file is a miss (404) — never the file's content.
        var root = Directory.CreateTempSubdirectory("smiff-blob-").FullName;
        var outside = Path.Combine(Path.GetDirectoryName(root)!, "smiff-blob-secret.txt");
        File.WriteAllText(outside, "TOPSECRET");
        try
        {
            BlobEndpoint.Read(new DiskSourceRepository(root), "right", "../../smiff-blob-secret.txt")
                .Should().BeOfType<NotFound>();
        }
        finally { File.Delete(outside); Directory.Delete(root, true); }
    }
}
