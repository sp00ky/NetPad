namespace NetPad.Apps.AI;

public sealed class FakeStreamingModelProvider : IModelProvider
{
    public string Id => "fake";

    public async IAsyncEnumerable<ModelEvent> CompleteAsync(
        ModelRequest request,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var scriptSummary = request.ScriptContext is null
            ? "I do not have an active script yet."
            : $"I can see {request.ScriptContext.Name} with {request.ScriptContext.Text.Length} characters.";

        foreach (var chunk in new[] { "Assistant connected. ", scriptSummary, " Ask me to explain, edit, or run the script." })
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(25, cancellationToken);
            yield return new ModelEvent.MessageDelta(chunk);
        }

        yield return new ModelEvent.Completed();
    }
}
