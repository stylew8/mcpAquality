using System.IO.Pipes;
using System.Text;
using McpAqualitySelenium.Transport;
using TestAqualitySelenium;

public sealed class NamedPipeTransport : ITransport, IDisposable
{
    private readonly NamedPipeServerStream _pipe;
    private StreamReader _reader;
    private StreamWriter _writer;

    public string Name { get; }

    private NamedPipeTransport(string pipeName)
    {
        Name = $"pipe:{pipeName}";
        _pipe = new NamedPipeServerStream(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Message,
            PipeOptions.Asynchronous
        );
    }

    public static async Task<NamedPipeTransport> CreateAsync(string pipeName, Logger logger, CancellationToken ct = default)
    {
        var transport = new NamedPipeTransport(pipeName);
        logger.Log($"Waiting for client on {transport.Name}...");
        await transport._pipe.WaitForConnectionAsync(ct);

        transport._pipe.ReadMode = PipeTransmissionMode.Message;

        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        transport._reader = new StreamReader(transport._pipe, utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 8192, leaveOpen: true);
        transport._writer = new StreamWriter(transport._pipe, utf8NoBom, bufferSize: 8192, leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n" 
        };

        logger.Log("Client connected");
        return transport;
    }

    public async Task<string?> ReadLineAsync(CancellationToken ct)
    {
        using var reg = ct.Register(static state => ((Stream)state!).Dispose(), _pipe, useSynchronizationContext: false);
        try
        {
            return await _reader.ReadLineAsync();
        }
        catch (ObjectDisposedException) when (ct.IsCancellationRequested)
        {
            return null;
        }
    }

    public Task WriteLineAsync(string line, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!_pipe.IsConnected) throw new IOException("Pipe is not connected.");
        return _writer.WriteLineAsync(line);
    }

    public void Dispose()
    {
        try { _writer?.Dispose(); } catch { /* ignore */ }
        try { _reader?.Dispose(); } catch { /* ignore */ }
        try { _pipe?.Dispose(); } catch { /* ignore */ }
    }
}
