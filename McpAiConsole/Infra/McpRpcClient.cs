using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace McpAiConsole.Infra;

public sealed class McpRpcClient : IAsyncDisposable
{
    private readonly string _pipeNameOrEndpoint;
    private readonly bool _debug;

    private Stream? _stream;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    private readonly CancellationTokenSource _cts = new();
    private Task? _recvLoop;

    private long _rpcId;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> _pending =
        new ConcurrentDictionary<long, TaskCompletionSource<JsonElement>>();

    public bool IsConnected { get; private set; }

    public McpRpcClient(string pipeNameOrEndpoint, bool debug = false)
    {
        _pipeNameOrEndpoint = pipeNameOrEndpoint;
        _debug = debug;
    }

    public async Task ConnectAsync(int connectTimeoutMs = 10000)
    {
        if (IsConnected) return;

        var tcpEp = Environment.GetEnvironmentVariable("MCP_TCP");
        if (!string.IsNullOrWhiteSpace(tcpEp) && TryParseHostPort(tcpEp, out var host, out var port))
        {
            var client = new TcpClient();
            var cts = new CancellationTokenSource(connectTimeoutMs);
            await client.ConnectAsync(host!, port, cts.Token);
            InitStreams(client.GetStream());
            IsConnected = true;
            if (_debug) Console.WriteLine($"[MCP] Connected via TCP {host}:{port}");
            StartRecvLoop();
            return;
        }

        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var socketPath = Environment.GetEnvironmentVariable("MCP_SOCKET");
            socketPath ??= $"/tmp/{_pipeNameOrEndpoint}.sock";

            var sock = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            var endPoint = new UnixDomainSocketEndPoint(socketPath);

            var cts = new CancellationTokenSource(connectTimeoutMs);
            using (cts.Token.Register(() => { try { sock.Dispose(); } catch { } }))
            {
                await sock.ConnectAsync(endPoint);
            }

            var ns = new NetworkStream(sock, ownsSocket: true);
            InitStreams(ns);
            IsConnected = true;
            if (_debug) Console.WriteLine($"[MCP] Connected via UDS {socketPath}");
            StartRecvLoop();
            return;
        }

        var pipe = new NamedPipeClientStream(
            ".",
            _pipeNameOrEndpoint,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);

        var connectCts = new CancellationTokenSource(connectTimeoutMs);
        await pipe.ConnectAsync(connectTimeoutMs, connectCts.Token);
        InitStreams(pipe);
        IsConnected = true;
        if (_debug) Console.WriteLine($"[MCP] Connected to pipe: {_pipeNameOrEndpoint}");
        StartRecvLoop();
    }

    public Task<T> CallToolAsync<T>(string toolName, object arguments, int timeoutMs = 30000)
    {
        var @params = new
        {
            name = toolName,
            arguments
        };
        return CallRawAsync<T>("tools/call", @params, timeoutMs);
    }

    public async Task<T> CallRawAsync<T>(string method, object @params, int timeoutMs = 30000)
    {
        if (!IsConnected) throw new InvalidOperationException("MCP is not connected");

        var id = Interlocked.Increment(ref _rpcId);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_pending.TryAdd(id, tcs))
            throw new InvalidOperationException("Unable to enqueue RPC waiter");

        var payload = new
        {
            jsonrpc = "2.0",
            id,
            method,
            @params
        };

        var json = JsonSerializer.Serialize(payload);
        if (_debug) Console.WriteLine($"[MCP␦] {json}");

        try
        {
            await _writer!.WriteLineAsync(json);
            await _writer.FlushAsync();
        }
        catch
        {
            _pending.TryRemove(id, out _);
            throw;
        }

        using var cts = new CancellationTokenSource(timeoutMs);
        using (cts.Token.Register(() =>
        {
            if (_pending.TryRemove(id, out var waiter))
            {
                waiter.TrySetException(new TimeoutException(
                    $"MCP server did not respond within {timeoutMs} ms for tool '{(method == "tools/call" ? ExtractName(@params) : method)}'"));
            }
        }))
        {
            var result = await tcs.Task.ConfigureAwait(false);
            if (typeof(T) == typeof(JsonElement))
            {
                return (T)(object)result;
            }
            var bytes = JsonSerializer.SerializeToUtf8Bytes(result);
            return JsonSerializer.Deserialize<T>(bytes)!;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            _cts.Cancel();
        }
        catch { /* ignore */ }

        try
        {
            if (_recvLoop != null) await _recvLoop.ConfigureAwait(false);
        }
        catch { /* ignore */ }

        try { _writer?.Dispose(); } catch { }
        try { _reader?.Dispose(); } catch { }
        try { _stream?.Dispose(); } catch { }

        IsConnected = false;
    }

    private void InitStreams(Stream transport)
    {
        _stream = transport;
        _reader = new StreamReader(_stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, bufferSize: 1 << 14);
        _writer = new StreamWriter(_stream, new UTF8Encoding(false), bufferSize: 1 << 14) { AutoFlush = false };
    }

    private void StartRecvLoop()
    {
        _recvLoop = Task.Run(async () =>
        {
            var token = _cts.Token;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var line = await _reader!.ReadLineAsync().ConfigureAwait(false);
                    if (line == null) break; // EOF

                    if (_debug) Console.WriteLine($"[MCP? {line}");

                    JsonDocument doc;
                    try
                    {
                        doc = JsonDocument.Parse(line);
                    }
                    catch
                    {
                        foreach (var obj in TrySplitJsonObjects(line))
                        {
                            ProcessIncoming(obj);
                        }
                        continue;
                    }

                    ProcessIncoming(doc.RootElement);
                }
            }
            catch (Exception ex)
            {
                if (_debug) Console.WriteLine($"[MCP] recv loop error: {ex.Message}");
            }
            finally
            {
                foreach (var kvp in _pending)
                {
                    if (_pending.TryRemove(kvp.Key, out var tcs))
                        tcs.TrySetException(new IOException("MCP connection closed"));
                }
                IsConnected = false;
            }
        }, _cts.Token);
    }

    private void ProcessIncoming(JsonElement root)
    {
        try
        {
            if (!root.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number)
            {
                if (_debug) Console.WriteLine("[MCP] notification/no-id received");
                return;
            }

            var id = idEl.GetInt64();

            if (root.TryGetProperty("error", out var errEl) &&
                errEl.ValueKind == JsonValueKind.Object)
            {
                string msg = "Unknown MCP error";
                if (errEl.TryGetProperty("message", out var msgEl) && msgEl.ValueKind == JsonValueKind.String)
                    msg = msgEl.GetString() ?? msg;

                if (_pending.TryRemove(id, out var waiter))
                    waiter.TrySetException(new InvalidOperationException($"MCP Error: {msg}"));
                return;
            }

            if (root.TryGetProperty("result", out var resultEl))
            {
                if (_pending.TryRemove(id, out var waiter))
                    waiter.TrySetResult(resultEl.Clone());
                else if (_debug)
                    Console.WriteLine($"[MCP] Orphan response id={id} (no waiter).");
                return;
            }

            if (_pending.TryRemove(id, out var waiter2))
                waiter2.TrySetResult(root.Clone());
        }
        catch (Exception ex)
        {
            // Никогда не роняем приёмник из-за кривого пакета — просто логируем.
            if (_debug) Console.WriteLine($"[MCP] process incoming error: {ex.Message}");
        }
    }


    private static bool TryParseHostPort(string s, out string? host, out int port)
    {
        host = null; port = 0;
        var parts = s.Split(':');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[1], out port)) return false;
        host = parts[0];
        return !string.IsNullOrWhiteSpace(host) && port > 0 && port < 65536;
    }

    private static string ExtractName(object @params)
    {
        try
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(@params));
            if (doc.RootElement.TryGetProperty("name", out var n))
                return n.GetString() ?? "unknown";
        }
        catch { }
        return "unknown";
    }

    private static JsonElement[] TrySplitJsonObjects(string line)
    {
        var list = new System.Collections.Generic.List<JsonElement>();
        var depth = 0;
        int start = -1;

        for (int i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '{')
            {
                if (depth == 0) start = i;
                depth++;
            }
            else if (ch == '}')
            {
                depth--;
                if (depth == 0 && start >= 0)
                {
                    var slice = line.Substring(start, i - start + 1);
                    try
                    {
                        using var d = JsonDocument.Parse(slice);
                        list.Add(d.RootElement.Clone());
                    }
                    catch { /* ignore */ }
                    start = -1;
                }
            }
        }
        return list.ToArray();
    }
}
