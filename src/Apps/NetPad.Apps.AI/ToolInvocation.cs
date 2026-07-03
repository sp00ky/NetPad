namespace NetPad.Apps.AI;

public sealed record ToolInvocation(
    string Id,
    string Name,
    IReadOnlyDictionary<string, object?> Arguments);
