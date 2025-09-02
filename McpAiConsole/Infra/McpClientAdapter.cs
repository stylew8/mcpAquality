namespace McpAiConsole.Infra;

public sealed class McpClientAdapter : IMcpClient
{
    private readonly McpRpcClient _inner;

    public McpClientAdapter(McpRpcClient inner) => _inner = inner;

    public async Task<T> CallAsync<T>(string tool, object args, int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var task = _inner.CallToolAsync<T>(tool, args);
        var completed = await Task.WhenAny(task, Task.Delay(timeoutMs, cts.Token));
        if (completed == task)
        {
            return await task;
        }
        throw new TimeoutException($"MCP tool '{tool}' timed out after {timeoutMs}ms");
    }
}