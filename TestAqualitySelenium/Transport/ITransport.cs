namespace McpAqualitySelenium.Transport;

public interface ITransport : IDisposable
{
    string Name { get; }
    Task<string?> ReadLineAsync(CancellationToken ct);
    Task WriteLineAsync(string line, CancellationToken ct);
}