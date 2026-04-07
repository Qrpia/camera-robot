using System.Net.Sockets;
using System.Text;

internal sealed class CameraClient : IDisposable
{
    private readonly BridgeOptions _options;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private DelimitedMessageReader? _reader;

    public CameraClient(BridgeOptions options)
    {
        _options = options;
    }

    public async Task ConnectAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                BridgeLogger.Log("INFO", $"CAMERA: Connecting to {_options.CameraIpAddress}:{_options.CameraPort}...");
                _client = new TcpClient();
                await ConnectWithTimeoutAsync(_client, _options.CameraIpAddress, _options.CameraPort, _options.CameraConnectTimeout, token);
                _stream = _client.GetStream();
                _reader = new DelimitedMessageReader(_stream, '\r', '\n');
                BridgeLogger.Log("INFO", "CAMERA: Connected.");
                return;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or SocketException)
            {
                DisposeConnection();
                BridgeLogger.Log("WARN", $"CAMERA connect retry: {ex.Message}");
                await Task.Delay(_options.ReconnectDelay, token);
            }
        }
    }

    public async Task ChangeProgramAsync(string programNumber, CancellationToken token)
    {
        EnsureConnected();
        var command = $"PW,1,{programNumber}\r";
        await WriteMessageAsync(command, token);
    }

    public async Task<string> ReadMessageAsync(CancellationToken token)
    {
        EnsureConnected();
        return await _reader!.ReadMessageAsync(_options.CameraReadTimeout, token);
    }

    public async Task<string> ReadNonPwMessageAsync(CancellationToken token)
    {
        for (var i = 0; i < 10; i++)
        {
            var raw = await ReadMessageAsync(token);
            var trimmed = raw.Trim();
            if (!string.Equals(trimmed, "PW", StringComparison.Ordinal))
            {
                return trimmed;
            }
        }

        throw new IOException("Received only camera ACK frames where data frame was expected.");
    }

    public async Task<int> DrainBufferedMessagesAsync(CancellationToken token)
    {
        EnsureConnected();
        return await _reader!.DrainBufferedMessagesAsync(token);
    }

    public void ResetConnection()
    {
        DisposeConnection();
    }

    private async Task WriteMessageAsync(string message, CancellationToken token)
    {
        EnsureConnected();
        var dataToSend = Encoding.ASCII.GetBytes(message);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(_options.WriteTimeout);

        try
        {
            await _stream!.WriteAsync(dataToSend.AsMemory(0, dataToSend.Length), timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Write timed out.");
        }
    }

    private static async Task ConnectWithTimeoutAsync(TcpClient client, string host, int port, TimeSpan timeout, CancellationToken token)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await client.ConnectAsync(host, port, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"Connect to {host}:{port} timed out.");
        }
    }

    private void EnsureConnected()
    {
        if (_stream is null || _reader is null || _client is null)
        {
            throw new IOException("Camera connection is not initialized.");
        }
    }

    private void DisposeConnection()
    {
        try { _stream?.Dispose(); } catch { }
        try { _client?.Dispose(); } catch { }
        _stream = null;
        _reader = null;
        _client = null;
    }

    public void Dispose()
    {
        DisposeConnection();
    }
}
