using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WodToolKit.Http
{
    /// <summary>
    /// 支持 SOCKS 代理的 HttpMessageHandler
    /// </summary>
    internal class SocksHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _proxyHost;
        private readonly int _proxyPort;
        private readonly ProxyType _proxyType;
        private readonly string _proxyUsername;
        private readonly string _proxyPassword;
        private readonly bool _allowAutoRedirect;
        private readonly bool _sslVerifyPeer;

        public SocksHttpMessageHandler(string proxyHost, int proxyPort, ProxyType proxyType,
            string proxyUsername, string proxyPassword, bool allowAutoRedirect, bool sslVerifyPeer)
        {
            _proxyHost = proxyHost;
            _proxyPort = proxyPort;
            _proxyType = proxyType;
            _proxyUsername = proxyUsername;
            _proxyPassword = proxyPassword;
            _allowAutoRedirect = allowAutoRedirect;
            _sslVerifyPeer = sslVerifyPeer;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await SendOnceAsync(request, cancellationToken).ConfigureAwait(false);

            // 跟随重定向（仅当显式开启）
            for (int redirects = 0; redirects < MaxRedirects && _allowAutoRedirect && IsRedirect(response.StatusCode); redirects++)
            {
                var location = response.Headers.Location;
                if (location == null)
                    break;

                var target = location.IsAbsoluteUri ? location : new Uri(request.RequestUri, location);
                var nextRequest = await CreateRedirectRequestAsync(request, target, response.StatusCode).ConfigureAwait(false);
                response.Dispose();
                request = nextRequest;
                response = await SendOnceAsync(request, cancellationToken).ConfigureAwait(false);
            }

            return response;
        }

        private const int MaxRedirects = 5;

        private static bool IsRedirect(HttpStatusCode statusCode)
        {
            return statusCode == HttpStatusCode.MovedPermanently
                || statusCode == HttpStatusCode.Found
                || statusCode == HttpStatusCode.SeeOther
                || statusCode == HttpStatusCode.TemporaryRedirect
                || (int)statusCode == 308;
        }

        private static async Task<HttpRequestMessage> CreateRedirectRequestAsync(
            HttpRequestMessage previous, Uri target, HttpStatusCode statusCode)
        {
            // 301/302/303 按惯例转为 GET，307/308 保留原方法和请求体
            var switchToGet = statusCode == HttpStatusCode.MovedPermanently
                || statusCode == HttpStatusCode.Found
                || statusCode == HttpStatusCode.SeeOther;

            var next = new HttpRequestMessage(switchToGet ? HttpMethod.Get : previous.Method, target);
            foreach (var header in previous.Headers)
            {
                if (string.Equals(header.Key, "Host", StringComparison.OrdinalIgnoreCase))
                    continue;
                next.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            if (!switchToGet && previous.Content != null)
            {
                var bytes = await previous.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                var content = new ByteArrayContent(bytes);
                foreach (var header in previous.Content.Headers)
                    content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                next.Content = content;
            }

            return next;
        }

        private async Task<HttpResponseMessage> SendOnceAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri;
            var destinationHost = uri.Host;
            var destinationPort = uri.Port > 0 ? uri.Port : (uri.Scheme == "https" ? 443 : 80);

            // 建立 SOCKS 连接
            Socket socket = null;
            NetworkStream stream = null;
            try
            {
                socket = await SocksWebProxy.CreateSocksConnectionAsync(
                    _proxyHost, _proxyPort, _proxyType,
                    destinationHost, destinationPort,
                    _proxyUsername, _proxyPassword, cancellationToken).ConfigureAwait(false);

                stream = new NetworkStream(socket, true);

                // 如果是 HTTPS，需要建立 TLS 连接
                Stream transportStream = stream;
                if (uri.Scheme == "https")
                {
                    var sslStream = new System.Net.Security.SslStream(stream, false, (sender, certificate, chain, sslPolicyErrors) =>
                    {
                        return !_sslVerifyPeer || sslPolicyErrors == System.Net.Security.SslPolicyErrors.None;
                    });
                    // .NET Standard 2.1 中 AuthenticateAsClientAsync 不接受 CancellationToken
                    await sslStream.AuthenticateAsClientAsync(destinationHost);
                    transportStream = sslStream;
                }

                // 构建 HTTP 请求
                var requestBuilder = new StringBuilder();
                requestBuilder.Append($"{request.Method} {uri.PathAndQuery} HTTP/1.1\r\n");
                requestBuilder.Append($"Host: {destinationHost}");
                if (!uri.IsDefaultPort && uri.Port > 0)
                    requestBuilder.Append($":{uri.Port}");
                requestBuilder.Append("\r\n");

                // 添加请求头
                foreach (var header in request.Headers)
                {
                    if (header.Key.ToLowerInvariant() == "host")
                        continue; // 已经添加了
                    foreach (var value in header.Value)
                    {
                        requestBuilder.Append($"{header.Key}: {value}\r\n");
                    }
                }

                // 添加内容
                if (request.Content != null)
                {
                    var contentHeaders = request.Content.Headers;
                    foreach (var header in contentHeaders)
                    {
                        foreach (var value in header.Value)
                        {
                            requestBuilder.Append($"{header.Key}: {value}\r\n");
                        }
                    }
                    requestBuilder.Append("\r\n");
                    // .NET Standard 2.1 中 ReadAsByteArrayAsync 不接受 CancellationToken
                    var contentBytes = await request.Content.ReadAsByteArrayAsync();
                    var requestBytes = Encoding.UTF8.GetBytes(requestBuilder.ToString());
                    await transportStream.WriteAsync(requestBytes, 0, requestBytes.Length, cancellationToken);
                    await transportStream.WriteAsync(contentBytes, 0, contentBytes.Length, cancellationToken);
                }
                else
                {
                    requestBuilder.Append("\r\n");
                    var requestBytes = Encoding.UTF8.GetBytes(requestBuilder.ToString());
                    await transportStream.WriteAsync(requestBytes, 0, requestBytes.Length, cancellationToken);
                }

                // 读取并解析响应（二进制安全：正文始终按字节处理）
                var reader = new SocksResponseReader(transportStream);

                int statusCode;
                List<KeyValuePair<string, string>> responseHeaderPairs;
                while (true)
                {
                    var headerBlock = await reader.ReadHeaderBlockAsync(cancellationToken).ConfigureAwait(false);
                    var lines = headerBlock.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length == 0)
                        throw new HttpRequestException("无效的 HTTP 响应");

                    var statusParts = lines[0].Split(' ');
                    if (statusParts.Length < 2 || !int.TryParse(statusParts[1], out statusCode))
                        throw new HttpRequestException($"无效的 HTTP 状态行: {lines[0]}");

                    responseHeaderPairs = new List<KeyValuePair<string, string>>();
                    for (int i = 1; i < lines.Length; i++)
                    {
                        var colonIndex = lines[i].IndexOf(':');
                        if (colonIndex > 0)
                        {
                            responseHeaderPairs.Add(new KeyValuePair<string, string>(
                                lines[i].Substring(0, colonIndex).Trim(),
                                lines[i].Substring(colonIndex + 1).Trim()));
                        }
                    }

                    // 跳过 100 Continue 等中间响应
                    if (statusCode >= 100 && statusCode < 200)
                        continue;
                    break;
                }

                byte[] bodyBytes;
                var noBody = request.Method == HttpMethod.Head || statusCode == 204 || statusCode == 304;

                if (noBody)
                {
                    bodyBytes = Array.Empty<byte>();
                }
                else if (IsChunked(responseHeaderPairs))
                {
                    bodyBytes = await ReadChunkedBodyAsync(reader, cancellationToken).ConfigureAwait(false);
                }
                else if (TryGetContentLength(responseHeaderPairs, out var contentLength))
                {
                    bodyBytes = await reader.ReadExactAsync(contentLength, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    bodyBytes = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                }

                var response = new HttpResponseMessage((HttpStatusCode)statusCode)
                {
                    RequestMessage = request,
                    Content = new ByteArrayContent(bodyBytes)
                };

                // 解析响应头（内容头交给 Content.Headers；Transfer-Encoding 已解码，不再透传）
                foreach (var header in responseHeaderPairs)
                {
                    if (string.Equals(header.Key, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!response.Headers.TryAddWithoutValidation(header.Key, header.Value))
                    {
                        response.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }

                return response;
            }
            finally
            {
                stream?.Dispose();
                socket?.Close();
            }
        }

        private static bool IsChunked(List<KeyValuePair<string, string>> headers)
        {
            foreach (var header in headers)
            {
                if (string.Equals(header.Key, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase)
                    && header.Value.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static bool TryGetContentLength(List<KeyValuePair<string, string>> headers, out int contentLength)
        {
            foreach (var header in headers)
            {
                if (string.Equals(header.Key, "Content-Length", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(header.Value.Trim(), out contentLength))
                    return true;
            }

            contentLength = 0;
            return false;
        }

        private static async Task<byte[]> ReadChunkedBodyAsync(SocksResponseReader reader, CancellationToken cancellationToken)
        {
            using var result = new MemoryStream();
            while (true)
            {
                var sizeLine = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                var semicolon = sizeLine.IndexOf(';');
                if (semicolon >= 0)
                    sizeLine = sizeLine.Substring(0, semicolon);

                if (!int.TryParse(sizeLine.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var chunkSize))
                    throw new HttpRequestException($"无效的 chunk 长度: {sizeLine}");

                if (chunkSize == 0)
                {
                    // 读掉 trailer，直到空行
                    while (true)
                    {
                        var trailer = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                        if (trailer.Length == 0)
                            break;
                    }
                    break;
                }

                var chunk = await reader.ReadExactAsync(chunkSize, cancellationToken).ConfigureAwait(false);
                result.Write(chunk, 0, chunk.Length);
                await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false); // chunk 末尾的 CRLF
            }

            return result.ToArray();
        }

        /// <summary>
        /// 响应读取器：按需从流中精确读取，避免把正文当作响应头读掉
        /// </summary>
        private sealed class SocksResponseReader
        {
            private readonly Stream _stream;

            public SocksResponseReader(Stream stream)
            {
                _stream = stream;
            }

            public async Task<int> ReadAsync(byte[] destination, int offset, int count, CancellationToken cancellationToken)
            {
                return await _stream.ReadAsync(destination, offset, count, cancellationToken).ConfigureAwait(false);
            }

            public async Task<byte[]> ReadExactAsync(int count, CancellationToken cancellationToken)
            {
                var result = new byte[count];
                var read = 0;
                while (read < count)
                {
                    var n = await ReadAsync(result, read, count - read, cancellationToken).ConfigureAwait(false);
                    if (n <= 0)
                        throw new HttpRequestException("响应体提前结束");
                    read += n;
                }
                return result;
            }

            public async Task<byte[]> ReadToEndAsync(CancellationToken cancellationToken)
            {
                using var result = new MemoryStream();
                var temp = new byte[8192];
                int n;
                while ((n = await _stream.ReadAsync(temp, 0, temp.Length, cancellationToken).ConfigureAwait(false)) > 0)
                    result.Write(temp, 0, n);

                return result.ToArray();
            }

            public async Task<string> ReadLineAsync(CancellationToken cancellationToken)
            {
                using var line = new MemoryStream();
                var one = new byte[1];
                while (true)
                {
                    var n = await ReadAsync(one, 0, 1, cancellationToken).ConfigureAwait(false);
                    if (n <= 0)
                        throw new HttpRequestException("解析响应时连接关闭");

                    if (one[0] == (byte)'\n')
                    {
                        var bytes = line.ToArray();
                        var length = bytes.Length;
                        if (length > 0 && bytes[length - 1] == (byte)'\r')
                            length--;
                        return Encoding.ASCII.GetString(bytes, 0, length);
                    }
                    line.WriteByte(one[0]);
                }
            }

            public async Task<string> ReadHeaderBlockAsync(CancellationToken cancellationToken)
            {
                using var header = new MemoryStream();
                var one = new byte[1];
                while (true)
                {
                    var n = await ReadAsync(one, 0, 1, cancellationToken).ConfigureAwait(false);
                    if (n <= 0)
                        throw new HttpRequestException("连接在响应头完成前关闭");

                    header.WriteByte(one[0]);
                    if (one[0] == (byte)'\n')
                    {
                        var bytes = header.GetBuffer();
                        var length = (int)header.Length;
                        if (length >= 4
                            && bytes[length - 1] == (byte)'\n'
                            && bytes[length - 2] == (byte)'\r'
                            && bytes[length - 3] == (byte)'\n'
                            && bytes[length - 4] == (byte)'\r')
                        {
                            return Encoding.ASCII.GetString(bytes, 0, length);
                        }
                    }
                }
            }
        }
    }

}
