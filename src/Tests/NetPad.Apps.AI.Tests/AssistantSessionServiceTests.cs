using NetPad.Apps.AI;

namespace NetPad.Apps.AI.Tests;

public class AssistantSessionServiceTests
{
    [Fact]
    public async Task SendAsync_StreamsProviderResponse()
    {
        var service = new AssistantSessionService(new FakeStreamingModelProvider());
        var request = new AssistantRequest(
            [new ChatMessage(ChatRole.User, "What can you see?")],
            new ScriptContext("active", "Scratch.csx", "1.Dump();"));

        var events = new List<AssistantEvent>();

        await foreach (var assistantEvent in service.SendAsync(request))
        {
            events.Add(assistantEvent);
        }

        Assert.Contains(events, e => e is AssistantEvent.MessageDelta { Text: var text } && text.Contains("Scratch.csx"));
        Assert.IsType<AssistantEvent.Completed>(events[^1]);
    }
}
