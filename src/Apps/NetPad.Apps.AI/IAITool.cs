namespace NetPad.Apps.AI;

public interface IAITool
{
    string Name { get; }

    ToolDescriptor Descriptor { get; }

    Task<ToolResult> InvokeAsync(ToolInvocation invocation, CancellationToken cancellationToken = default);
}
