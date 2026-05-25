using System.Diagnostics;
using System.Text;

namespace Smiff.Llm;

public sealed class ClaudeCliClient : ILlmClient
{
    private readonly string _model;
    private readonly string _executable;

    public ClaudeCliClient(string model, string executable = "claude")
    {
        _model = model;
        _executable = executable;
    }

    public async Task<string> CompleteAsync(
        string systemPrompt, string userPrompt, int maxTokens, CancellationToken ct)
    {
        return await RunAsync(systemPrompt, userPrompt, ct);
    }

    public async IAsyncEnumerable<string> StreamAsync(
        string systemPrompt,
        IReadOnlyList<ChatTurn> messages,
        int maxTokens,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var userPrompt = FlattenHistory(messages);
        var text = await RunAsync(systemPrompt, userPrompt, ct);
        if (!string.IsNullOrEmpty(text))
            yield return text;
    }

    private async Task<string> RunAsync(string systemPrompt, string userPrompt, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _executable,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("-p");
        psi.ArgumentList.Add("--system-prompt");
        psi.ArgumentList.Add(systemPrompt);
        psi.ArgumentList.Add("--tools");
        psi.ArgumentList.Add("");
        psi.ArgumentList.Add("--disable-slash-commands");
        psi.ArgumentList.Add("--no-session-persistence");
        psi.ArgumentList.Add("--output-format");
        psi.ArgumentList.Add("text");
        psi.ArgumentList.Add("--model");
        psi.ArgumentList.Add(_model);

        Console.Error.WriteLine(
            $"[claude-cli] invoking: {_executable} -p --model {_model} --output-format text " +
            $"--tools \"\" --disable-slash-commands --no-session-persistence " +
            $"--system-prompt <{systemPrompt.Length} chars>  (stdin: {userPrompt.Length} chars)");

        using var process = new Process { StartInfo = psi };
        process.Start();
        Console.Error.WriteLine($"[claude-cli] pid={process.Id}");

        // Drain stdout/stderr concurrently with writing stdin. A large prompt
        // (diff + files) plus any startup chatter on stderr can fill the kernel
        // pipe buffer (~64KB) and deadlock if we write stdin to completion first.
        // stderr is streamed line-by-line to our stderr so we can see what
        // claude is doing in real time.
        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = Task.Run(async () =>
        {
            var sb = new StringBuilder();
            string? line;
            while ((line = await process.StandardError.ReadLineAsync(ct)) is not null)
            {
                Console.Error.WriteLine($"[claude] {line}");
                sb.AppendLine(line);
            }
            return sb.ToString();
        }, ct);

        await process.StandardInput.WriteAsync(userPrompt.AsMemory(), ct);
        process.StandardInput.Close();

        await process.WaitForExitAsync(ct);
        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        Console.Error.WriteLine(
            $"[claude-cli] exit code={process.ExitCode}, stdout {stdout.Length} chars");

        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"`{_executable} -p` exited with code {process.ExitCode}: {stderr}");

        return stdout.TrimEnd('\r', '\n');
    }

    private static string FlattenHistory(IReadOnlyList<ChatTurn> messages)
    {
        if (messages.Count == 1 && messages[0].Role == "user")
            return messages[0].Content;

        var sb = new StringBuilder();
        for (var i = 0; i < messages.Count; i++)
        {
            var m = messages[i];
            var isLastUser = i == messages.Count - 1 && m.Role == "user";
            if (isLastUser)
            {
                sb.Append(m.Content);
            }
            else
            {
                sb.Append(m.Role == "user" ? "User: " : "Assistant: ");
                sb.AppendLine(m.Content);
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }
}
