using FluentAssertions;
using Smiff.Core;

namespace Smiff.Tests.Core;

public class DiskSourceRepositoryTests
{
    private static string NewRoot() =>
        Directory.CreateTempSubdirectory("smiff-disk-").FullName;

    [Fact]
    public void ReadFile_ReturnsContent_ForFileAtRef()
    {
        var root = NewRoot();
        try
        {
            var dir = Path.Combine(root, "right-sha");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "a.txt"), "hello");

            new DiskSourceRepository(root).ReadFile("right-sha", "a.txt")
                .Should().Be("hello");
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ReadFile_NestedPath_ReturnsContent()
    {
        var root = NewRoot();
        try
        {
            var dir = Path.Combine(root, "sha", "src", "Smiff");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "Program.cs"), "// code");

            new DiskSourceRepository(root).ReadFile("sha", "src/Smiff/Program.cs")
                .Should().Be("// code");
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ReadFile_UnknownPath_ReturnsNull()
    {
        var root = NewRoot();
        try
        {
            new DiskSourceRepository(root).ReadFile("sha", "missing.txt")
                .Should().BeNull();
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ReadFile_UnknownRef_ReturnsNull()
    {
        var root = NewRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "known"));
            File.WriteAllText(Path.Combine(root, "known", "a.txt"), "x");

            new DiskSourceRepository(root).ReadFile("unknown", "a.txt")
                .Should().BeNull();
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ReadFile_TraversalPath_ReturnsNull()
    {
        var root = NewRoot();
        var outside = Path.Combine(Path.GetDirectoryName(root)!, "smiff-secret.txt");
        File.WriteAllText(outside, "TOPSECRET");
        try
        {
            new DiskSourceRepository(root).ReadFile("sha", "../../smiff-secret.txt")
                .Should().BeNull();
        }
        finally { File.Delete(outside); Directory.Delete(root, true); }
    }
}
