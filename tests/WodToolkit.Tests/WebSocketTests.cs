using System.Text;
using WodToolKit.WebSocket;

namespace WodToolkit.Tests;

internal static class WebSocketTests
{
    internal static async Task RunAsync()
    {
        await MaskTest();
        await LengthTest(0, 0);
        await LengthTest(125, 125);
        await LengthTest(126, 126);
        await LengthTest(65535, 126);
        await LengthTest(65536, 127);
        await FragmentSendTest();
        await FragmentReceiveTest();
        await PingAutoPongTest();
        await CloseEventTest();
        await ConcurrentSendTest();
        HandshakeAcceptTest();
        await HandshakeRequestTest();
        await HandshakeResponseTest();
    }

    private static async Task MaskTest()
    {
        var duplex = new DuplexStream(Array.Empty<byte>());
        using var client = new WebSocketClient(duplex, new WebSocketClientOptions());
        await client.SendTextAsync("abc");

        byte[] raw = duplex.Written;
        Check.True((raw[1] & 0x80) != 0, "客户端发送帧必须设置掩码位");

        var frames = ReadFrames(raw, 1);
        Check.Equal(WebSocketOpCode.Text, frames[0].OpCode, "操作码不符");
        Check.Equal("abc", frames[0].GetText(), "掩码往返负载不符");
    }

    private static async Task LengthTest(int size, int expectedLengthCode)
    {
        var duplex = new DuplexStream(Array.Empty<byte>());
        using var client = new WebSocketClient(duplex, new WebSocketClientOptions());

        var data = new byte[size];
        for (int i = 0; i < size; i++)
            data[i] = (byte)(i % 251);

        await client.SendBinaryAsync(data);
        byte[] raw = duplex.Written;
        Check.Equal(expectedLengthCode, raw[1] & 0x7F, $"长度 {size} 的 7 位长度标记不符");

        var frames = ReadFrames(raw, 1);
        Check.Equal(size, frames[0].PayloadLength, $"长度 {size} 往返负载长度不符");
        for (int i = 0; i < size; i++)
        {
            if (frames[0].Payload[i] != data[i])
                throw new Exception($"长度 {size} 往返负载第 {i} 字节不符");
        }
    }

    private static async Task FragmentSendTest()
    {
        var duplex = new DuplexStream(Array.Empty<byte>());
        using var client = new WebSocketClient(duplex, new WebSocketClientOptions());

        await client.SendFrameAsync(WebSocketOpCode.Text, Encoding.UTF8.GetBytes("Hel"), false);
        await client.SendFrameAsync(WebSocketOpCode.Continuation, Encoding.UTF8.GetBytes("lo"), true);

        var frames = ReadFrames(duplex.Written, 2);
        Check.Equal(WebSocketOpCode.Text, frames[0].OpCode, "首帧操作码不符");
        Check.True(!frames[0].Fin, "首帧 FIN 应为 false");
        Check.Equal(WebSocketOpCode.Continuation, frames[1].OpCode, "续帧操作码不符");
        Check.True(frames[1].Fin, "末帧 FIN 应为 true");
    }

    private static async Task FragmentReceiveTest()
    {
        byte[] input = BuildServerFrames(
            (WebSocketOpCode.Text, Encoding.UTF8.GetBytes("Hel"), false),
            (WebSocketOpCode.Continuation, Encoding.UTF8.GetBytes("lo, "), false),
            (WebSocketOpCode.Continuation, Encoding.UTF8.GetBytes("WebSocket!"), true));

        var duplex = new DuplexStream(input);
        using var client = new WebSocketClient(duplex, new WebSocketClientOptions());

        WebSocketMessage? message = await client.ReceiveMessageAsync();
        Check.True(message != null, "消息不应为空");
        Check.Equal(WebSocketOpCode.Text, message!.OpCode, "消息类型应为 Text");
        Check.Equal("Hello, WebSocket!", message.Text, "分片重组结果不符");
    }

    private static async Task PingAutoPongTest()
    {
        byte[] input = BuildServerFrames(
            (WebSocketOpCode.Ping, Encoding.UTF8.GetBytes("hi"), true),
            (WebSocketOpCode.Text, Encoding.UTF8.GetBytes("ok"), true));

        var duplex = new DuplexStream(input);
        using var client = new WebSocketClient(duplex, new WebSocketClientOptions());

        WebSocketFrame frame = await client.ReceiveFrameAsync();
        Check.Equal(WebSocketOpCode.Text, frame.OpCode, "应跳过 Ping 返回后续文本帧");
        Check.Equal("ok", frame.GetText(), "文本帧内容不符");

        var written = ReadFrames(duplex.Written, 1);
        Check.Equal(WebSocketOpCode.Pong, written[0].OpCode, "应自动回复 Pong");
        Check.Equal("hi", written[0].GetText(), "Pong 负载应与 Ping 一致");
    }

    private static async Task CloseEventTest()
    {
        var payload = new byte[] { 0x03, 0xE9, (byte)'b', (byte)'y', (byte)'e' }; // 1001 bye
        byte[] input = BuildServerFrames((WebSocketOpCode.Close, payload, true));

        var duplex = new DuplexStream(input);
        using var client = new WebSocketClient(duplex, new WebSocketClientOptions());

        WebSocketCloseEventArgs? received = null;
        client.Closed += (_, e) => received = e;

        WebSocketFrame frame = await client.ReceiveFrameAsync();
        Check.Equal(WebSocketOpCode.Close, frame.OpCode, "应返回 Close 帧");
        Check.True(received != null, "应触发 Closed 事件");
        Check.Equal((ushort)1001, received!.StatusCode, "关闭状态码不符");
        Check.Equal("bye", received.Reason, "关闭原因不符");
        Check.True(received.IsRemote, "应标记为对端关闭");
        Check.Equal(WebSocketClientState.CloseReceived, client.State, "状态应为 CloseReceived（不自动关闭传输）");
    }

    private static async Task ConcurrentSendTest()
    {
        var duplex = new DuplexStream(Array.Empty<byte>());
        using var client = new WebSocketClient(duplex, new WebSocketClientOptions());

        var tasks = new List<Task>();
        for (int i = 0; i < 20; i++)
        {
            int index = i;
            tasks.Add(client.SendTextAsync("m" + index));
        }
        await Task.WhenAll(tasks);

        var frames = ReadFrames(duplex.Written, 20);
        var texts = new HashSet<string>();
        foreach (var frame in frames)
            texts.Add(frame.GetText());

        Check.Equal(20, texts.Count, "并发发送出现帧交错或丢失");
        for (int i = 0; i < 20; i++)
            Check.True(texts.Contains("m" + i), $"缺少消息 m{i}");
    }

    private static void HandshakeAcceptTest()
    {
        // RFC6455 示例
        Check.Equal("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=",
            WebSocketHandshake.ComputeAccept("dGhlIHNhbXBsZSBub25jZQ=="), "Sec-WebSocket-Accept 计算错误");
    }

    private static Task HandshakeRequestTest()
    {
        var options = new WebSocketClientOptions();
        options.Headers["Cookie"] = "a=1";
        options.Headers["User-Agent"] = "WodTest";
        options.Headers["Origin"] = "https://example.com";
        options.Headers["Authorization"] = "Bearer token";

        byte[] request = WebSocketHandshake.BuildRequest(new Uri("ws://example.com:8080/chat?x=1"), "KEY", options.Headers);
        string text = Encoding.UTF8.GetString(request);
        Check.True(text.Contains("GET /chat?x=1 HTTP/1.1"), "请求行不符");
        Check.True(text.Contains("Host: example.com:8080"), "Host 头不符");
        Check.True(text.Contains("Upgrade: websocket"), "缺少 Upgrade 头");
        Check.True(text.Contains("Sec-WebSocket-Key: KEY"), "缺少 Key 头");
        Check.True(text.Contains("Cookie: a=1"), "自定义 Cookie 头丢失");
        Check.True(text.Contains("User-Agent: WodTest"), "自定义 User-Agent 头丢失");
        Check.True(text.Contains("Origin: https://example.com"), "自定义 Origin 头丢失");
        Check.True(text.Contains("Authorization: Bearer token"), "自定义 Authorization 头丢失");

        var reserved = new WebSocketClientOptions();
        reserved.Headers["Host"] = "bad";
        Check.Throws<ArgumentException>(
            () => WebSocketHandshake.BuildRequest(new Uri("ws://example.com/"), "KEY", reserved.Headers),
            "覆盖保留头应抛异常");
        return Task.CompletedTask;
    }

    private static async Task HandshakeResponseTest()
    {
        const string key = "dGhlIHNhbXBsZSBub25jZQ==";
        string accept = WebSocketHandshake.ComputeAccept(key);
        string response = "HTTP/1.1 101 Switching Protocols\r\n"
            + "Upgrade: websocket\r\n"
            + "Connection: Upgrade\r\n"
            + "Sec-WebSocket-Accept: " + accept + "\r\n\r\n";

        var ok = new MemoryStream(Encoding.ASCII.GetBytes(response));
        await WebSocketHandshake.ValidateResponseAsync(ok, accept, CancellationToken.None);

        string wrong = response.Replace(accept, "AAAAAAAAAAAAAAAAAAAAAAAAAAA=");
        var bad = new MemoryStream(Encoding.ASCII.GetBytes(wrong));
        try
        {
            await WebSocketHandshake.ValidateResponseAsync(bad, accept, CancellationToken.None);
            throw new Exception("错误的 Accept 应校验失败");
        }
        catch (WebSocketClientException)
        {
            // 预期
        }
    }

    private static byte[] BuildServerFrames(params (WebSocketOpCode OpCode, byte[] Payload, bool Fin)[] frames)
    {
        using var stream = new MemoryStream();
        foreach (var frame in frames)
        {
            WebSocketFrameCodec.WriteFrameAsync(stream, frame.OpCode, frame.Payload, frame.Fin, false,
                CancellationToken.None).GetAwaiter().GetResult();
        }
        return stream.ToArray();
    }

    private static List<WebSocketFrame> ReadFrames(byte[] data, int count)
    {
        using var stream = new MemoryStream(data);
        var frames = new List<WebSocketFrame>();
        for (int i = 0; i < count; i++)
        {
            frames.Add(WebSocketFrameCodec.ReadFrameAsync(stream, 0, CancellationToken.None)
                .GetAwaiter().GetResult());
        }
        return frames;
    }
}
