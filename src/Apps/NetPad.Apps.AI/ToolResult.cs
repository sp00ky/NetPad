namespace NetPad.Apps.AI;

public sealed record ToolResult(bool IsSuccess, string Content)
{
    public static ToolResult Success(string content) => new(true, content);

    public static ToolResult Failure(string content) => new(false, content);
}
