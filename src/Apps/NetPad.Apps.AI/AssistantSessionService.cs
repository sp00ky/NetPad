namespace NetPad.Apps.AI;

public sealed class AssistantSessionService(IModelProvider modelProvider) : IAssistantSessionService
{
    public async IAsyncEnumerable<AssistantEvent> SendAsync(
        AssistantRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var modelRequest = new ModelRequest(
            request.Messages,
            request.ScriptContext,
            request.ModelSettings ?? ModelSettings.Default);

        await foreach (var modelEvent in modelProvider.CompleteAsync(modelRequest, cancellationToken))
        {
            yield return modelEvent switch
            {
                ModelEvent.MessageDelta messageDelta => new AssistantEvent.MessageDelta(messageDelta.Text),
                ModelEvent.ToolRequested toolRequested => new AssistantEvent.ToolRequested(toolRequested.Invocation),
                ModelEvent.Completed => new AssistantEvent.Completed(),
                _ => throw new NotSupportedException($"Unsupported model event: {modelEvent.GetType().Name}")
            };
        }
    }
}
