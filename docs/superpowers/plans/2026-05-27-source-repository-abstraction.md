# Source Repository Abstraction Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Put git behind an `ISourceRepository` interface so the render path can serve file content from plain disk files (and tests) instead of a real git repo, with production still defaulting to git.

**Architecture:** Render's only git touchpoint is `/api/blob` reading a file's text by `(ref, path)`. Extract that one method into `ISourceRepository`; rename the existing git-backed `RepoService` to `GitSourceRepository` (still the production default); add a `DiskSourceRepository` that reads `<root>/<ref>/<path>`; and add a `smiff render … --source-dir <dir>` flag that wires the disk implementation and skips the `.git` check. Analyze keeps using git concretely (decoupling it is a follow-up).

**Tech Stack:** .NET 10, `Microsoft.NET.Sdk.Web`, LibGit2Sharp, ASP.NET minimal APIs, xUnit + FluentAssertions + bunit.

**Spec:** `docs/superpowers/specs/2026-05-27-source-repository-abstraction-design.md`

---

## File Structure

**Create:**
- `src/Smiff/Core/ISourceRepository.cs` — the interface (`string? ReadFile(string @ref, string path)`).
- `src/Smiff/Core/GitSourceRepository.cs` — renamed from `RepoService.cs`; git-backed impl.
- `src/Smiff/Core/DiskSourceRepository.cs` — disk-backed impl, no git.
- `tests/Smiff.Tests/Core/DiskSourceRepositoryTests.cs` — disk impl tests (no git).
- `tests/Smiff.Tests/Api/BlobEndpointTests.cs` — endpoint seam test (no git).
- `tests/Smiff.Tests/Cli/RenderArgsTests.cs` — `--source-dir` arg parsing tests.

**Delete:**
- `src/Smiff/Core/RepoService.cs` (replaced by `GitSourceRepository.cs`).

**Modify:**
- `src/Smiff/Core/DiffProvider.cs` — depend on `GitSourceRepository`.
- `src/Smiff/Api/BlobEndpoint.cs` — depend on `ISourceRepository`; extract a testable `Read` handler using `TypedResults`.
- `src/Smiff/Cli/RenderCommand.cs` — register `ISourceRepository`; remove dead `DiffProvider` registration; add `--source-dir` flag + wiring + LLM cwd handling.
- `src/Smiff/Cli/AnalyzeCommand.cs` — rename references (`GitSourceRepository`, `ReadFile`).
- `src/Smiff/Smiff.csproj` — add `InternalsVisibleTo` for the test project.
- `tests/Smiff.Tests/Smiff.Tests.csproj` — add `FrameworkReference Microsoft.AspNetCore.App`.
- `tests/Smiff.Tests/Core/RepoServiceTests.cs` → rename to `GitSourceRepositoryTests.cs`, update references.
- `tests/Smiff.Tests/Core/DiffProviderTests.cs` — update references.
- `CLAUDE.md` — document `--source-dir`.

---

## Task 1: Extract `ISourceRepository` and rename the git impl

Pure rename + seam extraction, no behavior change. The existing (renamed) test suite is the safety net. After this task the build is green and `BlobEndpoint` depends on the interface.

**Files:**
- Create: `src/Smiff/Core/ISourceRepository.cs`
- Create: `src/Smiff/Core/GitSourceRepository.cs`
- Delete: `src/Smiff/Core/RepoService.cs`
- Modify: `src/Smiff/Core/DiffProvider.cs:7-9`
- Modify: `src/Smiff/Api/BlobEndpoint.cs:9-16`
- Modify: `src/Smiff/Cli/RenderCommand.cs:60-61`
- Modify: `src/Smiff/Cli/AnalyzeCommand.cs` (lines 17, 38, 57, 62)
- Modify: `tests/Smiff.Tests/Core/RepoServiceTests.cs` (rename → `GitSourceRepositoryTests.cs`)
- Modify: `tests/Smiff.Tests/Core/DiffProviderTests.cs:16,33,44`

- [ ] **Step 1: Create the interface**

Create `src/Smiff/Core/ISourceRepository.cs`:

```csharp
namespace Smiff.Core;

/// <summary>
/// Read-only access to a review's file content, addressed by a ref (e.g. a
/// commit SHA) and a repo-relative path. Abstracts away whether the content
/// comes from a real git repository or another store, so the render path can
/// run with git out of the loop.
/// </summary>
public interface ISourceRepository
{
    /// <summary>
    /// Full text of <paramref name="path"/> as it exists at
    /// <paramref name="ref"/>, or null if the file is absent at that ref.
    /// </summary>
    string? ReadFile(string @ref, string path);
}
```

- [ ] **Step 2: Create `GitSourceRepository` (renamed `RepoService`)**

Create `src/Smiff/Core/GitSourceRepository.cs` (class renamed, implements the interface, `ReadBlob`→`ReadFile`, param `sha`→`@ref`):

```csharp
using LibGit2Sharp;

namespace Smiff.Core;

public sealed class GitSourceRepository : ISourceRepository, IDisposable
{
    private readonly Repository _repo;

    public string RepoPath { get; }

    public GitSourceRepository(string repoPath)
    {
        RepoPath = Path.GetFullPath(repoPath);
        _repo = new Repository(RepoPath);
    }

    /// <summary>
    /// Walks upward from <paramref name="startPath"/> to find the working
    /// directory of the enclosing git repository. Handles worktrees
    /// (where the gitdir is inside the main repo's .git/worktrees/X)
    /// by asking libgit2 for the working directory directly.
    /// Returns null for bare repos or when no repo is found.
    /// </summary>
    public static string? Discover(string startPath)
    {
        var found = Repository.Discover(startPath);
        if (found is null) return null;
        using var repo = new Repository(found);
        var workdir = repo.Info.WorkingDirectory;
        if (workdir is null) return null;
        return Path.GetFullPath(workdir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
    }

    public string? ResolveRef(string refOrSha)
    {
        var obj = _repo.Lookup(refOrSha);
        return obj is Commit c ? c.Sha : null;
    }

    public string? ReadFile(string @ref, string path)
    {
        if (_repo.Lookup(@ref) is not Commit commit) return null;
        var entry = commit[path];
        if (entry?.Target is not Blob blob) return null;
        return blob.GetContentText();
    }

    internal Repository UnderlyingRepo => _repo;  // for DiffProvider

    public void Dispose() => _repo.Dispose();
}
```

- [ ] **Step 3: Delete the old file**

```bash
git rm src/Smiff/Core/RepoService.cs
```

- [ ] **Step 4: Update `DiffProvider` to depend on the concrete git impl**

In `src/Smiff/Core/DiffProvider.cs`, change the field and constructor types from `RepoService` to `GitSourceRepository`:

```csharp
    private readonly GitSourceRepository _repo;

    public DiffProvider(GitSourceRepository repo) => _repo = repo;
```

(The rest of `DiffProvider.cs` is unchanged — it still uses `_repo.UnderlyingRepo`.)

- [ ] **Step 5: Point the blob endpoint at the interface**

In `src/Smiff/Api/BlobEndpoint.cs`, change the injected type and method call. Replace the lambda parameter `RepoService repo` with `ISourceRepository repo` and `repo.ReadBlob(@ref, path)` with `repo.ReadFile(@ref, path)`:

```csharp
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
```

- [ ] **Step 6: Register the interface in render wiring; drop the dead `DiffProvider`**

In `src/Smiff/Cli/RenderCommand.cs`, replace:

```csharp
        builder.Services.AddSingleton(_ => new RepoService(file.Subject.RepoPath));
        builder.Services.AddSingleton<DiffProvider>();
```

with (register the interface; the `DiffProvider` registration is removed — render never injects it):

```csharp
        builder.Services.AddSingleton<ISourceRepository>(
            _ => new GitSourceRepository(file.Subject.RepoPath));
```

- [ ] **Step 7: Update analyze references**

In `src/Smiff/Cli/AnalyzeCommand.cs`:
- Line 17: `RepoService.Discover(...)` → `GitSourceRepository.Discover(...)`
- Line 38: `using (var probe = new RepoService(cwdRepo))` → `using (var probe = new GitSourceRepository(cwdRepo))`
- Line 57: `using var repo = new RepoService(cwdRepo);` → `using var repo = new GitSourceRepository(cwdRepo);`
- Line 62: `repo.ReadBlob(session.RightRef, p)` → `repo.ReadFile(session.RightRef, p)`

- [ ] **Step 8: Rename and update `RepoServiceTests`**

```bash
git mv tests/Smiff.Tests/Core/RepoServiceTests.cs tests/Smiff.Tests/Core/GitSourceRepositoryTests.cs
```

Then rewrite `tests/Smiff.Tests/Core/GitSourceRepositoryTests.cs` to use the new names (`GitSourceRepository`, `ReadFile`):

```csharp
using FluentAssertions;
using Smiff.Core;
using Smiff.Tests.TestHelpers;

namespace Smiff.Tests.Core;

public class GitSourceRepositoryTests
{
    [Fact]
    public void Discover_FromSubdirectory_FindsRepoRoot()
    {
        using var repo = new TempGitRepo();
        repo.Commit("init", new() { ["a.txt"] = "hi" });
        Directory.CreateDirectory(Path.Combine(repo.Path, "sub"));

        var found = GitSourceRepository.Discover(Path.Combine(repo.Path, "sub"));
        found.Should().Be(repo.Path);
    }

    [Fact]
    public void Discover_OutsideRepo_ReturnsNull()
    {
        var tmp = Directory.CreateTempSubdirectory("not-a-repo-").FullName;
        try
        {
            GitSourceRepository.Discover(tmp).Should().BeNull();
        }
        finally { Directory.Delete(tmp, true); }
    }

    [Fact]
    public void ReadFile_ReturnsContentAtRef()
    {
        using var repo = new TempGitRepo();
        var c1 = repo.Commit("v1", new() { ["a.txt"] = "first" });
        var c2 = repo.Commit("v2", new() { ["a.txt"] = "second" });

        using var svc = new GitSourceRepository(repo.Path);

        svc.ReadFile(c1.Sha, "a.txt").Should().Be("first");
        svc.ReadFile(c2.Sha, "a.txt").Should().Be("second");
    }

    [Fact]
    public void ReadFile_UnknownPath_ReturnsNull()
    {
        using var repo = new TempGitRepo();
        var c = repo.Commit("init", new() { ["a.txt"] = "x" });
        using var svc = new GitSourceRepository(repo.Path);

        svc.ReadFile(c.Sha, "missing.txt").Should().BeNull();
    }

    [Fact]
    public void ResolveRef_ResolvesShaAndBranch()
    {
        using var repo = new TempGitRepo();
        var c = repo.Commit("init", new() { ["a.txt"] = "x" });

        using var svc = new GitSourceRepository(repo.Path);

        svc.ResolveRef(c.Sha).Should().Be(c.Sha);
        svc.ResolveRef("HEAD").Should().Be(c.Sha);
    }
}
```

(Note: the two `ReadFile`/`ResolveRef` tests gained `using` on the service since `GitSourceRepository` is `IDisposable` — same as before, just tidied.)

- [ ] **Step 9: Update `DiffProviderTests` references**

In `tests/Smiff.Tests/Core/DiffProviderTests.cs`, change each `new RepoService(repo.Path)` to `new GitSourceRepository(repo.Path)` (3 occurrences, lines 16, 33, 44). Nothing else changes.

- [ ] **Step 10: Build and run the full suite**

Run: `dotnet build && dotnet test`
Expected: build succeeds; all existing tests PASS (the rename changed no behavior).

- [ ] **Step 11: Commit**

```bash
git add -A
git commit -m "refactor: extract ISourceRepository; rename RepoService to GitSourceRepository

Render now depends on ISourceRepository for blob content. Drop the dead
DiffProvider registration from render wiring. No behavior change.

Co-Authored-By: Claude Opus 4.7 (1M context) <noreply@anthropic.com>"
```

---

## Task 2: `DiskSourceRepository`

A git-free `ISourceRepository` that reads `<root>/<ref>/<path>`. TDD.

**Files:**
- Create: `src/Smiff/Core/DiskSourceRepository.cs`
- Test: `tests/Smiff.Tests/Core/DiskSourceRepositoryTests.cs`

- [ ] **Step 1: Write the failing tests**

Create `tests/Smiff.Tests/Core/DiskSourceRepositoryTests.cs`:

```csharp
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
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test --filter "FullyQualifiedName~DiskSourceRepositoryTests"`
Expected: FAIL — `DiskSourceRepository` does not exist (compile error).

- [ ] **Step 3: Implement `DiskSourceRepository`**

Create `src/Smiff/Core/DiskSourceRepository.cs`:

```csharp
namespace Smiff.Core;

/// <summary>
/// File content from a plain directory laid out as <c>&lt;root&gt;/&lt;ref&gt;/&lt;path&gt;</c>.
/// No git involved, so render can run against a snapshot of files. Refuses any
/// resolved path that escapes <c>root</c>.
/// </summary>
public sealed class DiskSourceRepository : ISourceRepository
{
    private readonly string _root;

    public DiskSourceRepository(string root) => _root = Path.GetFullPath(root);

    public string? ReadFile(string @ref, string path)
    {
        if (string.IsNullOrEmpty(@ref) || string.IsNullOrEmpty(path)) return null;

        var combined = Path.GetFullPath(Path.Combine(_root, @ref, path));
        // Refuse anything that resolves outside the root (e.g. via "..").
        if (combined != _root
            && !combined.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return null;

        return File.Exists(combined) ? File.ReadAllText(combined) : null;
    }
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: `dotnet test --filter "FullyQualifiedName~DiskSourceRepositoryTests"`
Expected: PASS (5 tests).

- [ ] **Step 5: Commit**

```bash
git add src/Smiff/Core/DiskSourceRepository.cs tests/Smiff.Tests/Core/DiskSourceRepositoryTests.cs
git commit -m "feat: add DiskSourceRepository (git-free ISourceRepository)

Co-Authored-By: Claude Opus 4.7 (1M context) <noreply@anthropic.com>"
```

---

## Task 3: Testable blob endpoint (prove the render seam without git)

Extract the endpoint logic into a `Read` handler using `TypedResults` (precise, assertable result types) and test it against `DiskSourceRepository`. TDD.

**Files:**
- Modify: `src/Smiff/Smiff.csproj` (add `InternalsVisibleTo`)
- Modify: `tests/Smiff.Tests/Smiff.Tests.csproj` (add `FrameworkReference`)
- Modify: `src/Smiff/Api/BlobEndpoint.cs`
- Test: `tests/Smiff.Tests/Api/BlobEndpointTests.cs`

- [ ] **Step 1: Expose internals to the test project**

In `src/Smiff/Smiff.csproj`, add a new `ItemGroup`:

```xml
  <ItemGroup>
    <InternalsVisibleTo Include="Smiff.Tests" />
  </ItemGroup>
```

- [ ] **Step 2: Give the test project the ASP.NET result types**

In `tests/Smiff.Tests/Smiff.Tests.csproj`, add a new `ItemGroup` (documented way to use ASP.NET Core types from a test project; harmless if already pulled in transitively):

```xml
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>
```

- [ ] **Step 3: Write the failing endpoint test**

Create `tests/Smiff.Tests/Api/BlobEndpointTests.cs`:

```csharp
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
```

- [ ] **Step 4: Run the test to verify it fails**

Run: `dotnet test --filter "FullyQualifiedName~BlobEndpointTests"`
Expected: FAIL — `BlobEndpoint.Read` does not exist (compile error).

- [ ] **Step 5: Extract the `Read` handler with `TypedResults`**

Rewrite `src/Smiff/Api/BlobEndpoint.cs`:

```csharp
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
```

- [ ] **Step 6: Run the test to verify it passes**

Run: `dotnet test --filter "FullyQualifiedName~BlobEndpointTests"`
Expected: PASS (3 tests).

- [ ] **Step 7: Run the full suite**

Run: `dotnet test`
Expected: all PASS.

- [ ] **Step 8: Commit**

```bash
git add src/Smiff/Smiff.csproj tests/Smiff.Tests/Smiff.Tests.csproj src/Smiff/Api/BlobEndpoint.cs tests/Smiff.Tests/Api/BlobEndpointTests.cs
git commit -m "test: cover blob endpoint serving content via ISourceRepository (no git)

Extract BlobEndpoint.Read with TypedResults so the render seam is testable
against DiskSourceRepository without a web host or git.

Co-Authored-By: Claude Opus 4.7 (1M context) <noreply@anthropic.com>"
```

---

## Task 4: `smiff render … --source-dir <dir>`

Add the CLI flag that wires `DiskSourceRepository`, skips the `.git` check, and uses the source dir as the LLM-resolution cwd. Unit-test arg parsing; smoke-test the running server.

**Files:**
- Modify: `src/Smiff/Cli/RenderCommand.cs`
- Test: `tests/Smiff.Tests/Cli/RenderArgsTests.cs`

- [ ] **Step 1: Write the failing arg-parse tests**

Create `tests/Smiff.Tests/Cli/RenderArgsTests.cs`:

```csharp
using FluentAssertions;
using Smiff.Cli;

namespace Smiff.Tests.Cli;

public class RenderArgsTests
{
    [Fact]
    public void Parses_File_Port_And_SourceDir()
    {
        var ok = RenderCommand.TryParseArgs(
            new[] { "a.json", "--source-dir", "/tmp/src", "--port", "5599" },
            out var file, out var port, out var sourceDir);

        ok.Should().BeTrue();
        file.Should().Be("a.json");
        port.Should().Be(5599);
        sourceDir.Should().Be("/tmp/src");
    }

    [Fact]
    public void SourceDir_DefaultsToNull()
    {
        RenderCommand.TryParseArgs(new[] { "a.json" }, out _, out _, out var sourceDir)
            .Should().BeTrue();
        sourceDir.Should().BeNull();
    }

    [Fact]
    public void SourceDir_WithoutValue_Fails()
    {
        RenderCommand.TryParseArgs(new[] { "a.json", "--source-dir" }, out _, out _, out _)
            .Should().BeFalse();
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter "FullyQualifiedName~RenderArgsTests"`
Expected: FAIL — `TryParseArgs` is `private` and has a 3-out-param signature (compile error).

- [ ] **Step 3: Extend `TryParseArgs` (make it `internal`, add `--source-dir`)**

In `src/Smiff/Cli/RenderCommand.cs`, replace the entire `TryParseArgs` method:

```csharp
    internal static bool TryParseArgs(string[] args, out string filePath, out int? port, out string? sourceDir)
    {
        filePath = "";
        port = null;
        sourceDir = null;
        string? path = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--port")
            {
                if (i + 1 >= args.Length || !int.TryParse(args[i + 1], out var p) || p < 1 || p > 65535)
                {
                    Console.Error.WriteLine("--port requires a valid TCP port (1-65535).");
                    return false;
                }
                port = p;
                i++;
            }
            else if (args[i] == "--source-dir")
            {
                if (i + 1 >= args.Length)
                {
                    Console.Error.WriteLine("--source-dir requires a directory path.");
                    return false;
                }
                sourceDir = args[i + 1];
                i++;
            }
            else if (path is null)
            {
                path = args[i];
            }
            else
            {
                Console.Error.WriteLine($"unexpected argument: {args[i]}");
                return false;
            }
        }
        if (path is null) return false;
        filePath = path;
        return true;
    }
```

- [ ] **Step 4: Wire the flag in `RunAsync`**

In `src/Smiff/Cli/RenderCommand.cs`, update the call site and source selection.

First, change the parse call and usage message at the top of `RunAsync`:

```csharp
        if (!TryParseArgs(args, out var filePath, out var requestedPort, out var sourceDir))
        {
            Console.Error.WriteLine("usage: smiff render <analysis-file> [--port <N>] [--source-dir <dir>]");
            return 1;
        }
```

Then **delete** the existing `.git` check block:

```csharp
        if (!Directory.Exists(Path.Combine(file.Subject.RepoPath, ".git")))
        {
            Console.Error.WriteLine(
                $"repo path from analysis file not found: {file.Subject.RepoPath}");
            return 1;
        }
```

and replace it with the source-selection block (placed right after the `AnalysisFileIo.LoadAsync` try/catch, before `var runner = new ProcessRunner();`):

```csharp
        // Choose where blob content comes from. Default is the real git repo
        // recorded in the analysis file; --source-dir reads plain files instead
        // (git out of the loop), so the repo need not exist on this machine.
        Func<ISourceRepository> makeSource;
        string llmCwd;
        if (sourceDir is not null)
        {
            if (!Directory.Exists(sourceDir))
            {
                Console.Error.WriteLine($"--source-dir not found: {sourceDir}");
                return 1;
            }
            var fullSourceDir = Path.GetFullPath(sourceDir);
            makeSource = () => new DiskSourceRepository(fullSourceDir);
            llmCwd = fullSourceDir;
        }
        else
        {
            if (!Directory.Exists(Path.Combine(file.Subject.RepoPath, ".git")))
            {
                Console.Error.WriteLine(
                    $"repo path from analysis file not found: {file.Subject.RepoPath}");
                return 1;
            }
            makeSource = () => new GitSourceRepository(file.Subject.RepoPath);
            llmCwd = file.Subject.RepoPath;
        }
```

Then change the LLM-resolution cwd from `file.Subject.RepoPath` to `llmCwd`:

```csharp
        var runner = new ProcessRunner();
        var llm = await CliShared.ResolveLlmProviderAsync(runner, llmCwd, required: false);
```

Finally, change the `ISourceRepository` registration (from Task 1) to use the selector:

```csharp
        builder.Services.AddSingleton<ISourceRepository>(_ => makeSource());
```

- [ ] **Step 5: Run the arg-parse tests, then the full suite**

Run: `dotnet test --filter "FullyQualifiedName~RenderArgsTests"`
Expected: PASS (3 tests).

Run: `dotnet test`
Expected: all PASS.

- [ ] **Step 6: Smoke-test render with git out of the loop**

Build, lay out a tiny source dir + analysis file, start the server in the background, and confirm `/api/blob` serves disk content with no git anywhere.

```bash
dotnet build

SMK=$(mktemp -d)
mkdir -p "$SMK/src/left" "$SMK/src/right"
printf 'old line\n' > "$SMK/src/left/a.txt"
printf 'new line\n' > "$SMK/src/right/a.txt"

cat > "$SMK/analysis.json" <<'JSON'
{
  "Version": 1,
  "Subject": {
    "RepoPath": "/does/not/exist",
    "LeftRef": "left",
    "RightRef": "right",
    "Source": { "Kind": "GitHubPr", "Title": "smoke", "Author": "t", "PrNumber": 1, "Body": null }
  },
  "Analysis": {
    "Status": "Done",
    "Segments": [
      {
        "Id": "11111111-1111-1111-1111-111111111111",
        "Title": "seg", "Description": "desc",
        "Changes": [
          { "Left":  { "File": "a.txt", "LineRange": { "FromLine": 1, "ToLine": 1 } },
            "Right": { "File": "a.txt", "LineRange": { "FromLine": 1, "ToLine": 1 } } }
        ],
        "SegmentThread": { "Id": "22222222-2222-2222-2222-222222222222", "Messages": [] }
      }
    ],
    "Error": null
  },
  "Annotations": []
}
JSON
```

Start the server in the background (do NOT block on a foreground `sleep`):

```bash
dotnet src/Smiff/bin/Debug/net10.0/Smiff.dll render "$SMK/analysis.json" --source-dir "$SMK/src" --port 5599
```

(run this with `run_in_background: true`). Then poll until it answers and check both refs:

```bash
for i in $(seq 1 30); do
  curl -sf "http://127.0.0.1:5599/api/blob?ref=right&path=a.txt" && break || true
done
echo "--- left ---"
curl -s "http://127.0.0.1:5599/api/blob?ref=left&path=a.txt"
echo "--- traversal (expect empty / not-200) ---"
curl -s -o /dev/null -w '%{http_code}\n' "http://127.0.0.1:5599/api/blob?ref=right&path=../../etc/hosts"
```

Expected: `right` returns `new line`, `left` returns `old line`, and the traversal request returns `400`. Confirms render serves content with no git in the loop. Then stop the background server and clean up:

```bash
rm -rf "$SMK"
```

- [ ] **Step 7: Commit**

```bash
git add src/Smiff/Cli/RenderCommand.cs tests/Smiff.Tests/Cli/RenderArgsTests.cs
git commit -m "feat: add 'render --source-dir' to serve blobs from disk, no git

Wires DiskSourceRepository and skips the .git check when --source-dir is
given; uses the source dir as the LLM-resolution cwd since the repo may be
absent.

Co-Authored-By: Claude Opus 4.7 (1M context) <noreply@anthropic.com>"
```

---

## Task 5: Document `--source-dir`

**Files:**
- Modify: `CLAUDE.md` (the "Running smiff" section)

- [ ] **Step 1: Add a note under "Running smiff"**

In `CLAUDE.md`, after the existing `dotnet src/Smiff/bin/Debug/net10.0/Smiff.dll render <analysis.json>` fenced block (and before the `RenderCommand calls UseStaticWebAssets()…` line), insert the following paragraph + fenced command. Use real triple-backtick fences for the command block:

> To render **without git** (e.g. on a machine that doesn't have the repo),
> point render at a directory of plain files laid out as `<dir>/<ref>/<path>`:
>
> &nbsp;&nbsp;&nbsp;&nbsp;`dotnet src/Smiff/bin/Debug/net10.0/Smiff.dll render <analysis.json> --source-dir <dir>`
>
> This skips the `.git` check and serves blob content via `DiskSourceRepository`
> instead of `GitSourceRepository`. Blob content is read by `(ref, path)` through
> `ISourceRepository` — the only git seam the render path uses.

I.e. the rendered `CLAUDE.md` gains a normal prose sentence, a fenced
single-line command, and the closing two-sentence paragraph above.

- [ ] **Step 2: Commit**

```bash
git add CLAUDE.md
git commit -m "docs: document 'render --source-dir' for git-free render

Co-Authored-By: Claude Opus 4.7 (1M context) <noreply@anthropic.com>"
```

---

## Final verification

- [ ] Run `dotnet build && dotnet test` — everything green.
- [ ] Confirm `git grep -n "RepoService" -- src tests` returns nothing (the rename is complete; scope to code, since the docs legitimately mention the old name).
- [ ] Confirm `git grep -n "ReadBlob" -- src tests` returns nothing.
