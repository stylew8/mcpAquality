using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace McpAiConsole.Infra;

public sealed class McpRpcClient : IAsyncDisposable
{
    private readonly string _pipeName;
    private readonly bool _debug;

    private NamedPipeClientStream? _pipe;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private Task? _readerLoop;

    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private int _requestId;

    public McpRpcClient(string pipeName, bool debug = false)
    {
        _pipeName = pipeName;
        _debug = debug;
    }

    public bool IsConnected => _pipe?.IsConnected ?? false;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        if (_pipe is { IsConnected: true })
        {
            if (_debug) Console.WriteLine($"[MCP] Already connected to pipe: {_pipeName}");
            return;
        }

        _pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await _pipe.ConnectAsync(60_000, ct);

        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        _reader = new StreamReader(_pipe, utf8NoBom, detectEncodingFromByteOrderMarks: false, bufferSize: 8192, leaveOpen: true);
        _writer = new StreamWriter(_pipe, utf8NoBom, bufferSize: 8192, leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n"
        };

        if (_debug) Console.WriteLine($"[MCP] Connected to pipe: {_pipeName}");

        _readerLoop ??= Task.Run(ReaderLoopAsync);
    }

    public async Task<T?> CallToolAsync<T>(string toolName, object arguments, CancellationToken ct = default)
    {
        if (_writer == null || _reader == null) throw new InvalidOperationException("Not connected. Call ConnectAsync first.");

        var id = Interlocked.Increment(ref _requestId);

        var request = new
        {
            jsonrpc = "2.0",
            id,
            method = "tools/call",
            @params = new
            {
                name = toolName,
                arguments
            }
        };

        var json = JsonSerializer.Serialize(request);

        if (_debug)
        {
            Console.ForegroundColor = ConsoleColor.DarkCyan;
            Console.WriteLine($"[MCP→] {json}");
            Console.ResetColor();
        }

        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, tcs))
            throw new InvalidOperationException("Duplicate request id.");

        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _writer.WriteLineAsync(json).ConfigureAwait(false);
            await _writer.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        linked.CancelAfter(TimeSpan.FromSeconds(30));

        using (linked.Token.Register(() => {
            if (_pending.TryRemove(id, out var wait)) wait.TrySetCanceled(linked.Token);
        }))
        {
            JsonElement envelope;
            try
            {
                envelope = await tcs.Task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"MCP server did not respond within 30 seconds for tool '{toolName}'");
            }

            if (_debug)
            {
                Console.ForegroundColor = ConsoleColor.DarkGreen;
                Console.WriteLine($"[MCP←] {envelope.GetRawText()}");
                Console.ResetColor();
            }

            if (envelope.TryGetProperty("error", out var err))
            {
                var msg = err.TryGetProperty("message", out var m) ? m.GetString() : err.ToString();
                throw new Exception($"MCP Error: {msg}");
            }

            if (!envelope.TryGetProperty("result", out var result))
                return default;

            if (typeof(T) == typeof(object) || typeof(T) == typeof(JsonElement))
                return (T?)(object?)result;

            var jsonResult = result.GetRawText();
            return JsonSerializer.Deserialize<T>(jsonResult, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
        }
    }

    private async Task ReaderLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var line = await _reader!.ReadLineAsync().ConfigureAwait(false);
                if (line is null) break; 
                if (string.IsNullOrWhiteSpace(line)) continue;

                JsonDocument doc;
                try { doc = JsonDocument.Parse(line); }
                catch (Exception ex)
                {
                    if (_debug) Console.WriteLine($"[MCP] Bad JSON line: {ex.Message}");
                    continue;
                }

                using (doc)
                {
                    var root = doc.RootElement;

                    if (root.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.Number)
                    {
                        var id = idProp.GetInt32();
                        if (_pending.TryRemove(id, out var waiter))
                        {
                            waiter.TrySetResult(root.Clone());
                        }
                        else
                        {
                            if (_debug) Console.WriteLine($"[MCP] Orphan response id={id} (no waiter).");
                        }
                    }
                    else
                    {
                        if (_debug) Console.WriteLine($"[MCP] Notification/event: {root.GetRawText()}");
                    }
                }
            }
        }
        catch (ObjectDisposedException) { /* shutting down */ }
        catch (OperationCanceledException) { /* cancel */ }
        catch (Exception ex)
        {
            foreach (var kv in _pending)
                kv.Value.TrySetException(ex);
            _pending.Clear();

            if (_debug) Console.WriteLine($"[MCP] ReaderLoop crashed: {ex}");
        }
        finally
        {
            if (_debug) Console.WriteLine("[MCP] ReaderLoop finished.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { if (_readerLoop != null) await Task.WhenAny(_readerLoop, Task.Delay(500)); } catch { }
        try { _writer?.Dispose(); } catch { }
        try { _reader?.Dispose(); } catch { }
        try { _pipe?.Dispose(); } catch { }
        _writeLock.Dispose();
        _cts.Dispose();
    }
}
