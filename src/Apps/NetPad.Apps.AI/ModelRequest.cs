namespace NetPad.Apps.AI;

public sealed record ModelRequest(
    IReadOnlyList<ChatMessage> Messages,
    ScriptContext? ScriptContext,
    ModelSettings Settings);
