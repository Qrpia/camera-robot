using System.Net.Sockets;
using System.Text;

internal sealed class DelimitedMessageReader
{
    private readonly NetworkStream _stream;
    private readonly char[] _delimiters;
    private readonly Queue<string> _frames = new();
    private readonly StringBuilder _partial = new();
    private readonly byte[] _buffer = new byte[1024];

    public DelimitedMessageReader(NetworkStream stream, params char[] delimiters)
    {
        _stream = stream;
        _delimiters = delimiters.Length > 0 ? delimiters : new[] { '\n' };
    }

    public async Task<string> ReadMessageAsync(TimeSpan timeout, CancellationToken token)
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
                throw new TimeoutException("Read timed out.");
            }

            if (bytesRead == 0)
            {
                throw new IOException("Remote side closed the TCP connection.");
            }

            var chunk = Encoding.ASCII.GetString(_buffer, 0, bytesRead);
            AppendChunk(chunk);

            if (_frames.Count > 0)
            {
                return _frames.Dequeue();
            }
        }
    }

    public async Task<int> DrainBufferedMessagesAsync(CancellationToken token)
    {
        var dropped = 0;
        while (_frames.Count > 0)
        {
            _frames.Dequeue();
            dropped++;
        }

        while (_stream.DataAvailable)
        {
            var bytesRead = await _stream.ReadAsync(_buffer.AsMemory(0, _buffer.Length), token);
            if (bytesRead <= 0)
            {
                break;
            }

            var chunk = Encoding.ASCII.GetString(_buffer, 0, bytesRead);
            AppendChunk(chunk);

            while (_frames.Count > 0)
            {
                _frames.Dequeue();
                dropped++;
            }
        }

        _partial.Clear();
        return dropped;
    }

    private void AppendChunk(string chunk)
    {
        _partial.Append(chunk);
        var current = _partial.ToString();
        var start = 0;

        for (var i = 0; i < current.Length; i++)
        {
            if (Array.IndexOf(_delimiters, current[i]) < 0)
            {
                continue;
            }

            var frame = current[start..i].Trim();
            if (frame.Length > 0)
            {
                _frames.Enqueue(frame);
            }

            start = i + 1;
        }

        _partial.Clear();
        if (start < current.Length)
        {
            _partial.Append(current[start..]);
        }
    }
}
