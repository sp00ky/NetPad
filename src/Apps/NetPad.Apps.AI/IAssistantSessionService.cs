namespace NetPad.Apps.AI;

public interface IAssistantSessionService
{
    IAsyncEnumerable<AssistantEvent> SendAsync(
        AssistantRequest request,
        CancellationToken cancellationToken = default);
}
