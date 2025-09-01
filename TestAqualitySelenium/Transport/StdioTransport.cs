using TestAqualitySelenium;

namespace McpAqualitySelenium.Transport;

public sealed class StdioTransport : ITransport
{
    public string Name => "stdio";

    public static StdioTransport Create(Logger logger)
    {
        logger.Log("Using STDIO transport");
        return new StdioTransport();
    }

    public Task<string?> ReadLineAsync(CancellationToken ct) => Console.In.ReadLineAsync()!;
    public Task WriteLineAsync(string line, CancellationToken ct) => Console.Out.WriteLineAsync(line);
    public void Dispose() { }
}