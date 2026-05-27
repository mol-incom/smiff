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
    public void Read_TraversalPath_ReturnsBadRequest()
    {
        var root = Directory.CreateTempSubdirectory("smiff-blob-").FullName;
        try
        {
            BlobEndpoint.Read(new DiskSourceRepository(root), "right", "../x")
                .Should().BeOfType<BadRequest<string>>();
        }
        finally { Directory.Delete(root, true); }
    }
}
