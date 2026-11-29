using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WodToolKit.WebSocket
{
    /// <summary>
    /// WebSocket 握手（内部）
    /// </summary>
    internal static class WebSocketHandshake
    {
        private const string HandshakeGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
        private const int MaxHeaderBytes = 64 * 1024;

        /// <summary>
        /// 生成 Sec-WebSocket-Key（16 字节随机数的 Base64）
        /// </summary>
        internal static string CreateKey()
        {
            var bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            return Convert.ToBase64String(bytes);
        }

        /// <summary>
        /// 计算 Sec-WebSocket-Accept
        /// </summary>
        internal static string ComputeAccept(string key)
        {
            using (var sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.ASCII.GetBytes(key + HandshakeGuid));
                return Convert.ToBase64String(hash);
            }
        }

        /// <summary>
        /// 构建 HTTP 升级请求
        /// </summary>
        internal static byte[] BuildRequest(Uri uri, string key, IDictionary<string, string>? headers)
        {
            var builder = new StringBuilder();
            string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
            string host = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";

            builder.Append("GET ").Append(path).Append(" HTTP/1.1\r\n");
            builder.Append("Host: ").Append(host).Append("\r\n");
            builder.Append("Upgrade: websocket\r\n");
            builder.Append("Connection: Upgrade\r\n");
            builder.Append("Sec-WebSocket-Key: ").Append(key).Append("\r\n");
            builder.Append("Sec-WebSocket-Version: 13\r\n");

            if (headers != null)
            {
                foreach (var header in headers)
                {
                    if (IsReservedHeader(header.Key))
                        throw new ArgumentException($"不允许自定义保留的握手头: {header.Key}", nameof(headers));
                    builder.Append(header.Key).Append(": ").Append(header.Value).Append("\r\n");
                }
            }

            builder.Append("\r\n");
            return Encoding.UTF8.GetBytes(builder.ToString());
        }

        private static bool IsReservedHeader(string name)
        {
            return name.Equals("Host", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Connection", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Sec-WebSocket-Version", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 校验握手响应（状态码 101 与 Sec-WebSocket-Accept）
        /// </summary>
        internal static async Task ValidateResponseAsync(Stream stream, string expectedAccept,
            CancellationToken cancellationToken)
        {
            string headerText = await ReadHeaderBlockAsync(stream, cancellationToken).ConfigureAwait(false);
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || string.IsNullOrEmpty(lines[0]))
                throw new WebSocketClientException(WebSocketFailureStage.Handshaking, "握手响应为空");

            string[] statusParts = lines[0].Split(' ');
            if (statusParts.Length < 2 || statusParts[1] != "101")
                throw new WebSocketClientException(WebSocketFailureStage.Handshaking,
                    $"握手失败，状态行: {lines[0]}");

            string? accept = null;
            bool upgradeOk = false;
            bool connectionOk = false;

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line))
                    continue;

                int colon = line.IndexOf(':');
                if (colon <= 0)
                    continue;

                string name = line.Substring(0, colon).Trim();
                string value = line.Substring(colon + 1).Trim();

                if (name.Equals("Sec-WebSocket-Accept", StringComparison.OrdinalIgnoreCase))
                    accept = value;
                else if (name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase))
                    upgradeOk = value.IndexOf("websocket", StringComparison.OrdinalIgnoreCase) >= 0;
                else if (name.Equals("Connection", StringComparison.OrdinalIgnoreCase))
                    connectionOk = value.IndexOf("upgrade", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            if (!upgradeOk)
                throw new WebSocketClientException(WebSocketFailureStage.Handshaking, "握手响应缺少 Upgrade: websocket");
            if (!connectionOk)
                throw new WebSocketClientException(WebSocketFailureStage.Handshaking, "握手响应缺少 Connection: Upgrade");
            if (!string.Equals(accept, expectedAccept, StringComparison.Ordinal))
                throw new WebSocketClientException(WebSocketFailureStage.Handshaking, "Sec-WebSocket-Accept 校验失败");
        }

        /// <summary>
        /// 逐字节读取到 CRLFCRLF，避免预读吞掉紧随其后的帧数据
        /// </summary>
        private static async Task<string> ReadHeaderBlockAsync(Stream stream, CancellationToken cancellationToken)
        {
            var buffer = new byte[1];
            var bytes = new List<byte>(1024);
            int matched = 0;

            while (true)
            {
                int read = await stream.ReadAsync(buffer, 0, 1, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    throw new WebSocketClientException(WebSocketFailureStage.Handshaking, "握手响应读取中断");

                bytes.Add(buffer[0]);
                if (bytes.Count > MaxHeaderBytes)
                    throw new WebSocketClientException(WebSocketFailureStage.Handshaking, "握手响应头过大");

                if ((matched == 0 && buffer[0] == (byte)'\r')
                    || (matched == 1 && buffer[0] == (byte)'\n')
                    || (matched == 2 && buffer[0] == (byte)'\r')
                    || (matched == 3 && buffer[0] == (byte)'\n'))
                {
                    matched++;
                    if (matched == 4)
                        break;
                }
                else
                {
                    matched = buffer[0] == (byte)'\r' ? 1 : 0;
                }
            }

            return Encoding.UTF8.GetString(bytes.ToArray(), 0, bytes.Count - 4);
        }
    }
}
