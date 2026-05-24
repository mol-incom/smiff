using Smiff.Adapters;

namespace Smiff.Tests.TestHelpers;

public sealed class FakeProcessRunner : IProcessRunner
{
    public List<(string Command, IReadOnlyList<string> Args)> Calls { get; } = new();
    public Queue<ProcessResult> Responses { get; } = new();

    public Task<ProcessResult> RunAsync(
        string command, IReadOnlyList<string> args, string? workingDirectory,
        CancellationToken ct)
    {
        Calls.Add((command, args));
        return Task.FromResult(Responses.Dequeue());
    }
}
