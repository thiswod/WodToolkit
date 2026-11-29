using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WodToolKit.Http;

namespace WodToolKit.WebSocket
{
    /// <summary>
    /// WebSocket 客户端状态
    /// </summary>
    public enum WebSocketClientState
    {
        /// <summary>未连接/已关闭</summary>
        Closed,
        /// <summary>连接中</summary>
        Connecting,
        /// <summary>握手中</summary>
        Handshaking,
        /// <summary>已打开</summary>
        Open,
        /// <summary>已收到对端 Close 帧（传输尚未关闭）</summary>
        CloseReceived,
        /// <summary>已异常中止</summary>
        Aborted
    }

    /// <summary>
    /// 手写 WebSocket 客户端（支持 SOCKS 代理与自定义握手头）
    /// </summary>
    public sealed class WebSocketClient : IDisposable
    {
        private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim _receiveLock = new SemaphoreSlim(1, 1);
        private readonly object _stateLock = new object();

        private WebSocketClientOptions _options;
        private Stream? _stream;
        private WebSocketClientState _state = WebSocketClientState.Closed;
        private bool _disposed;

        /// <summary>
        /// 创建客户端（使用默认选项，可在 ConnectAsync 时传入选项）
        /// </summary>
        public WebSocketClient()
            : this(new WebSocketClientOptions())
        {
        }

        private WebSocketClient(WebSocketClientOptions options)
        {
            _options = options;
        }

        /// <summary>
        /// 测试/内部用：基于已有流创建已打开的客户端
        /// </summary>
        internal WebSocketClient(Stream stream, WebSocketClientOptions options)
        {
            _stream = stream;
            _options = options;
            _state = WebSocketClientState.Open;
        }

        /// <summary>连接建立（握手成功）</summary>
        public event EventHandler<WebSocketConnectedEventArgs>? Connected;
        /// <summary>传输异常</summary>
        public event EventHandler<WebSocketErrorEventArgs>? Error;
        /// <summary>收到或发出 Close 帧</summary>
        public event EventHandler<WebSocketCloseEventArgs>? Closed;

        /// <summary>当前状态</summary>
        public WebSocketClientState State
        {
            get
            {
                lock (_stateLock)
                {
                    return _state;
                }
            }
        }

        /// <summary>
        /// 建立连接并完成 WebSocket 握手
        /// </summary>
        /// <param name="url">ws:// 或 wss:// 地址</param>
        /// <param name="options">连接选项；为空则使用默认选项</param>
        /// <param name="cancellationToken">取消令牌</param>
        public async Task ConnectAsync(string url, WebSocketClientOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentNullException(nameof(url));

            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
                || (uri.Scheme != "ws" && uri.Scheme != "wss"))
                throw new ArgumentException("URL 必须是 ws:// 或 wss:// 绝对地址", nameof(url));

            if (_stream != null)
                throw new InvalidOperationException("客户端已连接，不能重复连接");

            WebSocketClientOptions opts = options ?? _options;
            _options = opts;

            var stage = WebSocketFailureStage.Connecting;
            SetState(WebSocketClientState.Connecting);

            TimeSpan timeout = opts.HandshakeTimeout <= TimeSpan.Zero
                ? TimeSpan.FromSeconds(15)
                : opts.HandshakeTimeout;

            using var timeoutCts = new CancellationTokenSource(timeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
            CancellationToken token = linkedCts.Token;

            Socket? socket = null;
            Stream? transport = null;

            try
            {
                int port = uri.Port > 0 ? uri.Port : (uri.Scheme == "wss" ? 443 : 80);

                if (opts.HasProxy)
                {
                    if (opts.ProxyType == ProxyType.Http)
                        throw new WebSocketClientException(WebSocketFailureStage.Connecting,
                            "WebSocket 模块仅支持 SOCKS4/SOCKS5 代理");

                    socket = await SocksWebProxy.CreateSocksConnectionAsync(
                        opts.ProxyHost!, opts.ProxyPort, opts.ProxyType,
                        uri.Host, port, opts.ProxyUsername!, opts.ProxyPassword!, token).ConfigureAwait(false);
                }
                else
                {
                    socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    Task connectTask = socket.ConnectAsync(uri.Host, port);
                    Task completed = await Task.WhenAny(connectTask, Task.Delay(Timeout.Infinite, token))
                        .ConfigureAwait(false);
                    if (completed != connectTask)
                        token.ThrowIfCancellationRequested();
                    await connectTask.ConfigureAwait(false);
                }

                transport = new NetworkStream(socket, true);
                socket = null; // 由 NetworkStream 持有

                if (uri.Scheme == "wss")
                {
                    stage = WebSocketFailureStage.Handshaking;
                    var sslStream = new SslStream(transport, false,
                        (sender, certificate, chain, errors) => !opts.SslVerifyPeer || errors == SslPolicyErrors.None);
                    try
                    {
                        await sslStream.AuthenticateAsClientAsync(uri.Host).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (!(ex is OperationCanceledException))
                    {
                        sslStream.Dispose();
                        throw new WebSocketClientException(WebSocketFailureStage.Handshaking, "TLS 握手失败", ex);
                    }
                    transport = sslStream;
                }

                stage = WebSocketFailureStage.Handshaking;
                SetState(WebSocketClientState.Handshaking);

                string key = WebSocketHandshake.CreateKey();
                byte[] requestBytes = WebSocketHandshake.BuildRequest(uri, key, opts.Headers);

                await transport.WriteAsync(requestBytes, 0, requestBytes.Length, token).ConfigureAwait(false);
                await transport.FlushAsync(token).ConfigureAwait(false);
                await WebSocketHandshake.ValidateResponseAsync(transport, WebSocketHandshake.ComputeAccept(key), token)
                    .ConfigureAwait(false);

                _stream = transport;
                transport = null;
                SetState(WebSocketClientState.Open);
                Connected?.Invoke(this, new WebSocketConnectedEventArgs(uri));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                transport?.Dispose();
                socket?.Dispose();
                SetState(WebSocketClientState.Aborted);
                throw new WebSocketClientException(stage, $"WebSocket 握手超时（{timeout.TotalSeconds:0.#} 秒）");
            }
            catch (OperationCanceledException)
            {
                transport?.Dispose();
                socket?.Dispose();
                SetState(WebSocketClientState.Closed);
                throw;
            }
            catch (Exception ex)
            {
                transport?.Dispose();
                socket?.Dispose();
                SetState(WebSocketClientState.Aborted);

                WebSocketClientException exception = ex as WebSocketClientException
                    ?? new WebSocketClientException(stage, "WebSocket 连接失败", ex);
                RaiseError(exception.Stage, exception);
                throw exception;
            }
        }

        /// <summary>
        /// 发送一条完整文本消息
        /// </summary>
        public Task SendTextAsync(string text, CancellationToken cancellationToken = default)
        {
            return SendFrameAsync(WebSocketOpCode.Text, Encoding.UTF8.GetBytes(text ?? string.Empty), true,
                cancellationToken);
        }

        /// <summary>
        /// 发送一条完整二进制消息
        /// </summary>
        public Task SendBinaryAsync(byte[] data, CancellationToken cancellationToken = default)
        {
            return SendFrameAsync(WebSocketOpCode.Binary, data ?? Array.Empty<byte>(), true, cancellationToken);
        }

        /// <summary>
        /// 发送单帧（客户端发送时自动掩码）；通过 fin=false 可自行分片
        /// </summary>
        public async Task SendFrameAsync(WebSocketOpCode opCode, byte[]? payload, bool fin,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            Stream? stream = _stream;
            if (stream == null || State != WebSocketClientState.Open)
                throw new InvalidOperationException("WebSocket 未处于打开状态");

            await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await WebSocketFrameCodec.WriteFrameAsync(stream, opCode, payload ?? Array.Empty<byte>(), fin, true,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                WebSocketClientException exception = ex as WebSocketClientException
                    ?? new WebSocketClientException(WebSocketFailureStage.Transmitting, "发送帧失败", ex);
                RaiseError(exception.Stage, exception);
                throw exception;
            }
            finally
            {
                _sendLock.Release();
            }
        }

        /// <summary>
        /// 读取单个帧（Ping 自动回 Pong；收到 Close 时触发 Closed 事件并原样返回该帧）
        /// </summary>
        public async Task<WebSocketFrame> ReceiveFrameAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            Stream? stream = _stream;
            if (stream == null)
                throw new InvalidOperationException("WebSocket 未连接");

            await _receiveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await ReceiveFrameCoreAsync(stream, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _receiveLock.Release();
            }
        }

        /// <summary>
        /// 读取一条完整消息（自动重组分片）；收到 Close 帧时返回 null
        /// </summary>
        public async Task<WebSocketMessage?> ReceiveMessageAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            Stream? stream = _stream;
            if (stream == null)
                throw new InvalidOperationException("WebSocket 未连接");

            await _receiveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                WebSocketFrame first = await ReceiveFrameCoreAsync(stream, cancellationToken).ConfigureAwait(false);
                if (first.OpCode == WebSocketOpCode.Close)
                    return null;
                if (first.OpCode != WebSocketOpCode.Text && first.OpCode != WebSocketOpCode.Binary)
                    throw new WebSocketClientException(WebSocketFailureStage.Transmitting,
                        $"非法的消息起始帧: {first.OpCode}");

                long limit = _options.MaxFramePayloadSize > 0 ? _options.MaxFramePayloadSize : int.MaxValue;
                using var buffer = new MemoryStream();
                buffer.Write(first.Payload, 0, first.Payload.Length);
                long total = first.Payload.Length;
                bool fin = first.Fin;

                while (!fin)
                {
                    WebSocketFrame next = await ReceiveFrameCoreAsync(stream, cancellationToken).ConfigureAwait(false);
                    if (next.OpCode == WebSocketOpCode.Close)
                        return null;
                    if (next.OpCode != WebSocketOpCode.Continuation)
                        throw new WebSocketClientException(WebSocketFailureStage.Transmitting,
                            $"分片重组收到非续帧: {next.OpCode}");

                    total += next.Payload.Length;
                    if (total > limit)
                        throw new WebSocketClientException(WebSocketFailureStage.Transmitting, "重组消息超过上限");

                    buffer.Write(next.Payload, 0, next.Payload.Length);
                    fin = next.Fin;
                }

                return new WebSocketMessage(first.OpCode, buffer.ToArray());
            }
            finally
            {
                _receiveLock.Release();
            }
        }

        /// <summary>
        /// 发送 Close 帧并关闭传输（尽力而为，异常不向外抛出）
        /// </summary>
        public async Task CloseAsync(ushort statusCode = 1000, string? reason = null,
            CancellationToken cancellationToken = default)
        {
            Stream? stream = _stream;
            if (stream == null)
                return;

            byte[] payload = BuildClosePayload(statusCode, reason);
            try
            {
                await SendFrameInternalAsync(WebSocketOpCode.Close, payload, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // 尽力发送关闭帧，失败时直接关闭传输
            }
            finally
            {
                bool remoteClosed = State == WebSocketClientState.CloseReceived;
                SetState(WebSocketClientState.Closed);
                CloseTransport();
                if (!remoteClosed)
                    Closed?.Invoke(this, new WebSocketCloseEventArgs(statusCode, reason, false));
            }
        }

        private async Task<WebSocketFrame> ReceiveFrameCoreAsync(Stream stream, CancellationToken cancellationToken)
        {
            while (true)
            {
                WebSocketFrame frame;
                try
                {
                    frame = await WebSocketFrameCodec.ReadFrameAsync(stream, _options.MaxFramePayloadSize,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    WebSocketClientException exception = ex as WebSocketClientException
                        ?? new WebSocketClientException(WebSocketFailureStage.Transmitting, "接收帧失败", ex);
                    SetState(WebSocketClientState.Aborted);
                    CloseTransport();
                    RaiseError(exception.Stage, exception);
                    throw exception;
                }

                switch (frame.OpCode)
                {
                    case WebSocketOpCode.Ping:
                        await SendFrameInternalAsync(WebSocketOpCode.Pong, frame.Payload, cancellationToken)
                            .ConfigureAwait(false);
                        continue;

                    case WebSocketOpCode.Pong:
                        continue;

                    case WebSocketOpCode.Close:
                        SetState(WebSocketClientState.CloseReceived);
                        ushort statusCode = ReadCloseCode(frame.Payload);
                        string? reason = ReadCloseReason(frame.Payload);
                        Closed?.Invoke(this, new WebSocketCloseEventArgs(statusCode, reason, true));
                        return frame;

                    default:
                        return frame;
                }
            }
        }

        private async Task SendFrameInternalAsync(WebSocketOpCode opCode, byte[] payload,
            CancellationToken cancellationToken)
        {
            Stream? stream = _stream;
            if (stream == null)
                return;

            await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await WebSocketFrameCodec.WriteFrameAsync(stream, opCode, payload, true, true, cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        private void CloseTransport()
        {
            Stream? stream = Interlocked.Exchange(ref _stream, null);
            if (stream != null)
            {
                try
                {
                    stream.Dispose();
                }
                catch
                {
                    // 忽略关闭时的异常
                }
            }
        }

        private void SetState(WebSocketClientState state)
        {
            lock (_stateLock)
            {
                _state = state;
            }
        }

        private void RaiseError(WebSocketFailureStage stage, Exception exception)
        {
            try
            {
                Error?.Invoke(this, new WebSocketErrorEventArgs(stage, exception));
            }
            catch
            {
                // 事件处理器异常不应掩盖原始错误
            }
        }

        private static byte[] BuildClosePayload(ushort statusCode, string? reason)
        {
            byte[] reasonBytes = Encoding.UTF8.GetBytes(reason ?? string.Empty);
            if (reasonBytes.Length > 123)
            {
                var truncated = new byte[123];
                Buffer.BlockCopy(reasonBytes, 0, truncated, 0, 123);
                reasonBytes = truncated;
            }

            var payload = new byte[2 + reasonBytes.Length];
            payload[0] = (byte)(statusCode >> 8);
            payload[1] = (byte)(statusCode & 0xFF);
            Buffer.BlockCopy(reasonBytes, 0, payload, 2, reasonBytes.Length);
            return payload;
        }

        private static ushort ReadCloseCode(byte[] payload)
        {
            if (payload.Length < 2)
                return 1005;
            return (ushort)((payload[0] << 8) | payload[1]);
        }

        private static string? ReadCloseReason(byte[] payload)
        {
            if (payload.Length <= 2)
                return null;
            return Encoding.UTF8.GetString(payload, 2, payload.Length - 2);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(WebSocketClient));
        }

        /// <summary>
        /// 释放资源（不发送 Close 帧）
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            SetState(WebSocketClientState.Closed);
            CloseTransport();
            _sendLock.Dispose();
            _receiveLock.Dispose();
        }
    }
}
