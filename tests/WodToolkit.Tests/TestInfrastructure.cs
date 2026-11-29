using System.Net;
using System.Net.Sockets;
using System.Text;

namespace WodToolkit.Tests;

internal static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{message}: expected={expected}, actual={actual}");
    }

    public static void Throws<T>(Action action, string message) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new Exception($"{message}: 未抛出 {typeof(T).Name}");
    }
}

/// <summary>
/// 双向内存流：读取来自预置输入，写入被捕获
/// </summary>
internal sealed class DuplexStream : Stream
{
    private readonly MemoryStream _input;
    private readonly MemoryStream _output = new();
    private readonly object _writeLock = new();

    public DuplexStream(byte[] input)
    {
        _input = new MemoryStream(input);
    }

    public byte[] Written => _output.ToArray();

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush() { }

    public override int Read(byte[] buffer, int offset, int count) => _input.Read(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count)
    {
        lock (_writeLock)
        {
            _output.Write(buffer, offset, count);
        }
    }
}

/// <summary>
/// 极简本地 HTTP 服务器（TcpListener，无需 URL ACL），用于 README 回归
/// </summary>
internal sealed class LocalHttpServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;

    public string BaseUrl { get; }

    public LocalHttpServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        _loop = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                TcpClient client = await _listener.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => HandleAsync(client));
            }
            catch
            {
                break;
            }
        }
    }

    private static async Task HandleAsync(TcpClient client)
    {
        using (client)
        using (NetworkStream stream = client.GetStream())
        {
            string headers = await ReadUntilAsync(stream, "\r\n\r\n");
            int contentLength = ParseContentLength(headers);
            if (contentLength > 0)
            {
                var body = new byte[contentLength];
                int read = 0;
                while (read < contentLength)
                {
                    int n = await stream.ReadAsync(body.AsMemory(read, contentLength - read));
                    if (n == 0) break;
                    read += n;
                }
            }

            string requestLine = headers.Split("\r\n")[0];
            string[] parts = requestLine.Split(' ');
            string target = parts.Length > 1 ? parts[1] : "/";
            string path = target.Split('?')[0];

            string extraHeaders = string.Empty;
            string bodyText;
            switch (path)
            {
                case "/search":
                    bodyText = "{\"ok\":true,\"query\":\"" + target + "\"}";
                    break;
                case "/login":
                    bodyText = "{\"ok\":true,\"user\":\"admin\"}";
                    break;
                case "/users":
                    bodyText = "{\"ok\":true,\"created\":true}";
                    break;
                case "/protected":
                    bodyText = "{\"ok\":true}";
                    extraHeaders = "Set-Cookie: session=srv123; Path=/\r\nSet-Cookie: theme=dark; Path=/\r\n";
                    break;
                default:
                    bodyText = "{\"ok\":true,\"method\":\"" + (parts.Length > 0 ? parts[0] : "GET") + "\"}";
                    break;
            }

            byte[] bodyBytes = Encoding.UTF8.GetBytes(bodyText);
            var response = new StringBuilder();
            response.Append("HTTP/1.1 200 OK\r\n");
            response.Append("Content-Type: application/json; charset=utf-8\r\n");
            response.Append("Content-Length: ").Append(bodyBytes.Length).Append("\r\n");
            response.Append("X-Multi: a\r\nX-Multi: b\r\n");
            response.Append(extraHeaders);
            response.Append("Connection: close\r\n\r\n");

            byte[] headerBytes = Encoding.UTF8.GetBytes(response.ToString());
            await stream.WriteAsync(headerBytes);
            await stream.WriteAsync(bodyBytes);
            await stream.FlushAsync();
        }
    }

    private static async Task<string> ReadUntilAsync(Stream stream, string marker)
    {
        byte[] markerBytes = Encoding.ASCII.GetBytes(marker);
        var bytes = new List<byte>();
        var buffer = new byte[1];

        while (true)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, 1));
            if (read == 0) break;
            bytes.Add(buffer[0]);

            if (bytes.Count < markerBytes.Length) continue;

            bool matched = true;
            for (int i = 0; i < markerBytes.Length; i++)
            {
                if (bytes[bytes.Count - markerBytes.Length + i] != markerBytes[i])
                {
                    matched = false;
                    break;
                }
            }
            if (matched) break;
        }

        return Encoding.ASCII.GetString(bytes.ToArray());
    }

    private static int ParseContentLength(string headers)
    {
        foreach (string line in headers.Split("\r\n"))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(line.Substring("Content-Length:".Length).Trim(), out int length))
                return length;
        }
        return 0;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        try
        {
            _loop.Wait(1000);
        }
        catch
        {
            // 忽略退出异常
        }
        _cts.Dispose();
    }
}
