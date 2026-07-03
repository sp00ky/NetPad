namespace NetPad.Apps.AI;

public interface IModelProvider
{
    string Id { get; }

    IAsyncEnumerable<ModelEvent> CompleteAsync(
        ModelRequest request,
        CancellationToken cancellationToken = default);
}
