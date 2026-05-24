namespace Smiff.Adapters;

public sealed record ProcessResult(int ExitCode, string Stdout, string Stderr);

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(
        string command,
        IReadOnlyList<string> args,
        string? workingDirectory,
        CancellationToken ct);
}
