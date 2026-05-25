using FluentAssertions;
using Smiff.Core;
using Smiff.Llm;
using Smiff.Tests.TestHelpers;

namespace Smiff.Tests.Core;

public class ChatServiceTests
{
    [Fact]
    public async Task Stream_EmitsChunksFromUnderlyingClient()
    {
        var fake = new FakeLlmClient();
        fake.StreamResponses.Enqueue(new[] { "Hello", ", ", "world" });
        var svc = new ChatService(fake, new NullAnalyzerLog());

        var collected = new List<string>();
        await foreach (var chunk in svc.StreamAsync(
            systemContext: "ctx",
            threadHistory: new List<ThreadMessage>
            {
                new(Guid.NewGuid(), MessageRole.User, "hi", DateTimeOffset.UtcNow)
            },
            ct: CancellationToken.None))
        {
            collected.Add(chunk);
        }

        collected.Should().Equal("Hello", ", ", "world");
    }

    [Fact]
    public async Task Stream_PassesSystemAndHistoryToClient()
    {
        var fake = new FakeLlmClient();
        fake.StreamResponses.Enqueue(Array.Empty<string>());
        var svc = new ChatService(fake, new NullAnalyzerLog());

        await foreach (var _ in svc.StreamAsync("system text",
            new List<ThreadMessage>
            {
                new(Guid.NewGuid(), MessageRole.User, "u1", DateTimeOffset.UtcNow),
                new(Guid.NewGuid(), MessageRole.Assistant, "a1", DateTimeOffset.UtcNow),
            }, CancellationToken.None))
        { }

        fake.StreamCalls.Should().ContainSingle();
        var (sys, msgs) = fake.StreamCalls[0];
        sys.Should().Be("system text");
        msgs.Should().HaveCount(2);
        msgs[0].Role.Should().Be("user");
        msgs[1].Role.Should().Be("assistant");
    }
}
