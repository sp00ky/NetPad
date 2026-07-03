namespace NetPad.Apps.AI;

public abstract record ModelEvent
{
    public sealed record MessageDelta(string Text) : ModelEvent;

    public sealed record ToolRequested(ToolInvocation Invocation) : ModelEvent;

    public sealed record Completed : ModelEvent;
}
