namespace NetPad.Apps.AI;

public sealed record AssistantRequest(
    IReadOnlyList<ChatMessage> Messages,
    ScriptContext? ScriptContext = null,
    ModelSettings? ModelSettings = null);
