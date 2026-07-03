namespace NetPad.Apps.AI;

public sealed record ToolDescriptor(
    string Name,
    string Description,
    ToolApprovalRequirement ApprovalRequirement);
