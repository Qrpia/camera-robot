using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var scenarioPath = args.Length > 0
    ? args[0]
    : Path.Combine(AppContext.BaseDirectory, "scenarios", "happy-path.json");

if (!File.Exists(scenarioPath))
{
    Console.WriteLine($"Scenario file not found: {scenarioPath}");
    return 2;
}

var scenarioJson = await File.ReadAllTextAsync(scenarioPath);
var scenario = JsonSerializer.Deserialize<HarnessScenario>(scenarioJson, new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true
});

if (scenario is null)
{
    Console.WriteLine("Failed to parse scenario.");
    return 2;
}

using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};

Console.WriteLine($"Running scenario: {scenario.Name}");

var camera = new CameraSim(scenario.CameraListenIp, scenario.CameraListenPort);
var robot = new RobotSim(scenario.BridgeListenIp, scenario.BridgeListenPort);

await camera.StartAsync(shutdown.Token);

var cameraTask = camera.RunScriptAsync(scenario.CameraScript, shutdown.Token);
var robotTask = robot.RunScriptAsync(scenario.RobotScript, shutdown.Token);

try
{
    await Task.WhenAll(cameraTask, robotTask);
    Console.WriteLine($"SCENARIO PASS: {scenario.Name}");
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine($"SCENARIO FAIL: {scenario.Name}");
    Console.WriteLine(ex.Message);
    return 1;
}
finally
{
    await camera.StopAsync();
}

internal sealed record HarnessScenario
{
    public string Name { get; init; } = "Unnamed";
    public string CameraListenIp { get; init; } = "127.0.0.1";
    public int CameraListenPort { get; init; } = 18500;
    public string BridgeListenIp { get; init; } = "127.0.0.1";
    public int BridgeListenPort { get; init; } = 12021;
    public List<ScriptStep> CameraScript { get; init; } = new();
    public List<ScriptStep> RobotScript { get; init; } = new();
}

internal sealed record ScriptStep
{
    public string Action { get; init; } = string.Empty;
    public string? Data { get; init; }
    public string? ExpectRegex { get; init; }
    public int DelayMs { get; init; }
    public int TimeoutMs { get; init; } = 8000;
    public int SplitAt { get; init; }
}

internal sealed class CameraSim
{
    private readonly TcpListener _listener;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private DelimitedReader? _reader;

    public CameraSim(string ip, int port)
    {
        _listener = new TcpListener(IPAddress.Parse(ip), port);
    }

    public Task StartAsync(CancellationToken token)
    {
        _listener.Start();
        Console.WriteLine("CameraSim listening.");
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        try { _stream?.Dispose(); } catch { }
        try { _client?.Dispose(); } catch { }
        _listener.Stop();
        await Task.CompletedTask;
    }

    public async Task RunScriptAsync(IReadOnlyList<ScriptStep> steps, CancellationToken token)
    {
        foreach (var step in steps)
        {
            if (step.DelayMs > 0)
            {
                await Task.Delay(step.DelayMs, token);
            }

            var action = step.Action.ToLowerInvariant();
            switch (action)
            {
                case "expect_from_bridge":
                    await ExecuteWithReconnectAsync(async () =>
                    {
                        await EnsureConnectedAsync(token);
                        var incoming = await _reader!.ReadAsync(TimeSpan.FromMilliseconds(step.TimeoutMs), token);
                        AssertMatches("CameraSim expected data from bridge", incoming, step);
                        Console.WriteLine($"CameraSim RX: {incoming}");
                    }, token);
                    break;

                case "send_to_bridge":
                    await ExecuteWithReconnectAsync(async () =>
                    {
                        await EnsureConnectedAsync(token);
                        await SendAsync(_stream!, step.Data ?? string.Empty, step.SplitAt, token);
                        Console.WriteLine($"CameraSim TX: {step.Data}");
                    }, token);
                    break;

                case "disconnect":
                    Console.WriteLine("CameraSim disconnect.");
                    Disconnect();
                    break;

                case "delay":
                    break;

                default:
                    throw new InvalidOperationException($"CameraSim unknown action: {step.Action}");
            }
        }
    }

    private async Task EnsureConnectedAsync(CancellationToken token)
    {
        if (_client is { Connected: true } && _stream is not null && _reader is not null)
        {
            return;
        }

        _client = await _listener.AcceptTcpClientAsync(token);
        _stream = _client.GetStream();
        _reader = new DelimitedReader(_stream, '\r', '\n');
        Console.WriteLine("CameraSim client connected.");
    }

    private void Disconnect()
    {
        try { _stream?.Dispose(); } catch { }
        try { _client?.Dispose(); } catch { }
        _stream = null;
        _client = null;
        _reader = null;
    }

    private static async Task SendAsync(NetworkStream stream, string payload, int splitAt, CancellationToken token)
    {
        var bytes = Encoding.ASCII.GetBytes(payload);
        if (splitAt > 0 && splitAt < bytes.Length)
        {
            await stream.WriteAsync(bytes.AsMemory(0, splitAt), token);
            await Task.Delay(20, token);
            await stream.WriteAsync(bytes.AsMemory(splitAt), token);
        }
        else
        {
            await stream.WriteAsync(bytes.AsMemory(), token);
        }
    }

    private static void AssertMatches(string context, string value, ScriptStep step)
    {
        if (!string.IsNullOrWhiteSpace(step.ExpectRegex))
        {
            if (!Regex.IsMatch(value, step.ExpectRegex))
            {
                throw new InvalidOperationException($"{context}: '{value}' does not match regex '{step.ExpectRegex}'.");
            }

            return;
        }

        if (step.Data is not null && !string.Equals(value, step.Data, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{context}: expected '{step.Data}', got '{value}'.");
        }
    }

    private async Task ExecuteWithReconnectAsync(Func<Task> action, CancellationToken token)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (IsReconnectable(ex))
        {
            Disconnect();
            await EnsureConnectedAsync(token);
            await action();
        }
    }

    private static bool IsReconnectable(Exception ex)
    {
        return ex is IOException or SocketException or ObjectDisposedException;
    }
}

internal sealed class RobotSim
{
    private readonly string _bridgeIp;
    private readonly int _bridgePort;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private DelimitedReader? _reader;

    public RobotSim(string bridgeIp, int bridgePort)
    {
        _bridgeIp = bridgeIp;
        _bridgePort = bridgePort;
    }

    public async Task RunScriptAsync(IReadOnlyList<ScriptStep> steps, CancellationToken token)
    {
        foreach (var step in steps)
        {
            if (step.DelayMs > 0)
            {
                await Task.Delay(step.DelayMs, token);
            }

            var action = step.Action.ToLowerInvariant();
            switch (action)
            {
                case "connect":
                    await ConnectAsync(token);
                    break;

                case "send_to_bridge":
                    await ExecuteWithReconnectAsync(async () =>
                    {
                        await EnsureConnectedAsync(token);
                        await SendAsync(_stream!, step.Data ?? string.Empty, step.SplitAt, token);
                        Console.WriteLine($"RobotSim TX: {step.Data}");
                    }, token);
                    break;

                case "expect_from_bridge":
                    await ExecuteWithReconnectAsync(async () =>
                    {
                        await EnsureConnectedAsync(token);
                        var incoming = await _reader!.ReadAsync(TimeSpan.FromMilliseconds(step.TimeoutMs), token);
                        AssertMatches("RobotSim expected data from bridge", incoming, step);
                        Console.WriteLine($"RobotSim RX: {incoming}");
                    }, token);
                    break;

                case "disconnect":
                    Console.WriteLine("RobotSim disconnect.");
                    Disconnect();
                    break;

                case "reconnect":
                    Disconnect();
                    await Task.Delay(50, token);
                    await ConnectAsync(token);
                    break;

                case "delay":
                    break;

                default:
                    throw new InvalidOperationException($"RobotSim unknown action: {step.Action}");
            }
        }
    }

    private async Task EnsureConnectedAsync(CancellationToken token)
    {
        if (_client is { Connected: true } && _stream is not null && _reader is not null)
        {
            return;
        }

        await ConnectAsync(token);
    }

    private async Task ConnectAsync(CancellationToken token)
    {
        _client = new TcpClient();
        await _client.ConnectAsync(_bridgeIp, _bridgePort, token);
        _stream = _client.GetStream();
        _reader = new DelimitedReader(_stream, '\r', '\n');
        Console.WriteLine("RobotSim connected.");
    }

    private void Disconnect()
    {
        try { _stream?.Dispose(); } catch { }
        try { _client?.Dispose(); } catch { }
        _stream = null;
        _client = null;
        _reader = null;
    }

    private static async Task SendAsync(NetworkStream stream, string payload, int splitAt, CancellationToken token)
    {
        var bytes = Encoding.ASCII.GetBytes(payload);
        if (splitAt > 0 && splitAt < bytes.Length)
        {
            await stream.WriteAsync(bytes.AsMemory(0, splitAt), token);
            await Task.Delay(20, token);
            await stream.WriteAsync(bytes.AsMemory(splitAt), token);
        }
        else
        {
            await stream.WriteAsync(bytes.AsMemory(), token);
        }
    }

    private static void AssertMatches(string context, string value, ScriptStep step)
    {
        if (!string.IsNullOrWhiteSpace(step.ExpectRegex))
        {
            if (!Regex.IsMatch(value, step.ExpectRegex))
            {
                throw new InvalidOperationException($"{context}: '{value}' does not match regex '{step.ExpectRegex}'.");
            }

            return;
        }

        if (step.Data is not null && !string.Equals(value, step.Data, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{context}: expected '{step.Data}', got '{value}'.");
        }
    }

    private async Task ExecuteWithReconnectAsync(Func<Task> action, CancellationToken token)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (IsReconnectable(ex))
        {
            Disconnect();
            await Task.Delay(50, token);
            await ConnectAsync(token);
            await action();
        }
    }

    private static bool IsReconnectable(Exception ex)
    {
        return ex is IOException or SocketException or ObjectDisposedException;
    }
}

internal sealed class DelimitedReader
{
    private readonly NetworkStream _stream;
    private readonly char[] _delimiters;
    private readonly Queue<string> _frames = new();
    private readonly StringBuilder _partial = new();
    private readonly byte[] _buffer = new byte[1024];

    public DelimitedReader(NetworkStream stream, params char[] delimiters)
    {
        _stream = stream;
        _delimiters = delimiters.Length == 0 ? new[] { '\n' } : delimiters;
    }

    public async Task<string> ReadAsync(TimeSpan timeout, CancellationToken token)
    {
        if (_frames.Count > 0)
        {
            return _frames.Dequeue();
        }

        while (true)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(timeout);

            int bytesRead;
            try
            {
                bytesRead = await _stream.ReadAsync(_buffer.AsMemory(0, _buffer.Length), timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException("Read timeout in simulator.");
            }

            if (bytesRead == 0)
            {
                throw new IOException("Remote closed connection.");
            }

            var chunk = Encoding.ASCII.GetString(_buffer, 0, bytesRead);
            Append(chunk);
            if (_frames.Count > 0)
            {
                return _frames.Dequeue();
            }
        }
    }

    private void Append(string chunk)
    {
        _partial.Append(chunk);
        var full = _partial.ToString();
        var start = 0;

        for (var i = 0; i < full.Length; i++)
        {
            if (Array.IndexOf(_delimiters, full[i]) >= 0)
            {
                var frame = full[start..i].Trim();
                if (frame.Length > 0)
                {
                    _frames.Enqueue(frame);
                }

                start = i + 1;
            }
        }

        _partial.Clear();
        if (start < full.Length)
        {
            _partial.Append(full[start..]);
        }
    }
}
