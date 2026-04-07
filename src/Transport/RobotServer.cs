using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class RobotServer : IDisposable
{
    private readonly BridgeOptions _options;
    private readonly TcpListener _listener;
    private TcpClient? _client;
    private NetworkStream? _stream;
    private DelimitedMessageReader? _reader;

    public RobotServer(BridgeOptions options)
    {
        _options = options;
        var hostIp = IPAddress.Parse(_options.HostIpAddress);
        _listener = new TcpListener(hostIp, _options.ServerPort);
    }

    public void Start()
    {
        BridgeLogger.Log("INFO", $"Opening IP Address: {_options.HostIpAddress}");
        BridgeLogger.Log("INFO", $"Starting to listen on port: {_options.ServerPort}");
        _listener.Start();
    }

    public async Task ConnectAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                BridgeLogger.Log("INFO", "ROBOT: Waiting for connection...");
                var candidate = await _listener.AcceptTcpClientAsync(token);
                var endpoint = candidate.Client.RemoteEndPoint as IPEndPoint;
                var remoteIp = endpoint?.Address.ToString() ?? "unknown";

                if (!string.Equals(remoteIp, _options.AllowedRobotIp, StringComparison.Ordinal))
                {
                    BridgeLogger.Log("WARN", $"Rejected robot connection from unauthorized IP: {remoteIp}");
                    candidate.Dispose();
                    continue;
                }

                _client = candidate;
                _stream = _client.GetStream();
                _reader = new DelimitedMessageReader(_stream, '\r', '\n');
                BridgeLogger.Log("INFO", $"ROBOT: Connected from {remoteIp}.");
                return;
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
            {
                DisposeConnection();
                if (token.IsCancellationRequested)
                {
                    return;
                }

                BridgeLogger.Log("WARN", $"ROBOT connect retry: {ex.Message}");
                await Task.Delay(_options.ReconnectDelay, token);
            }
        }
    }

    public async Task<string> ReadMessageAsync(CancellationToken token)
    {
        EnsureConnected();
        return await _reader!.ReadMessageAsync(_options.RobotReadTimeout, token);
    }

    public async Task SendMessageAsync(string message, CancellationToken token)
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

    public void ResetConnection()
    {
        DisposeConnection();
    }

    private void EnsureConnected()
    {
        if (_stream is null || _reader is null || _client is null)
        {
            throw new IOException("Robot connection is not initialized.");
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
        _listener.Stop();
    }
}
