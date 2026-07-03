namespace NetPad.Apps.AI;

public abstract record AssistantEvent
{
    public sealed record MessageDelta(string Text) : AssistantEvent;

    public sealed record ToolRequested(ToolInvocation Invocation) : AssistantEvent;

    public sealed record ToolCompleted(string InvocationId, ToolResult Result) : AssistantEvent;

    public sealed record Completed : AssistantEvent;
}
