namespace NetPad.Apps.AI;

public sealed record ScriptContext(
    string Id,
    string Name,
    string Text,
    string? SelectedText = null,
    string? TargetFramework = null,
    string? ConnectionName = null);
