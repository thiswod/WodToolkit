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
    public partial class HttpRequestClass
    {
        private async Task<HttpRequestClass> ExecuteRequestAsync(HttpClient client, HttpRequestMessage request, CancellationToken ct)
        {
            try
            {
                using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
                await ProcessResponseAsync(response).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // 包含取消（OperationCanceledException）：与 Send 保持一致，统一转成错误响应，不向调用方抛异常
                CreateErrorResponse(ex);
            }
            return this;
        }
        private void CreateErrorResponse(Exception ex)
        {
            _responseData = new HttpResponseData
            {
                StatusCode = 0, // 自定义错误状态
                Body = JsonSerializer.Serialize(new
                {
                    error = true,
                    message = ex.Message,
                    type = ex.GetType().Name
                }),
                RequestHeaders = ex is HttpRequestException hre ?
                    hre.ToString() : string.Empty
            };
        }
        private async Task ProcessResponseAsync(HttpResponseMessage response)
        {
            // 获取原始响应字节流
            byte[] rawBytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

            // 尝试自动解压 GZIP 内容
            string body = TryDecompressGzip(rawBytes, response.Content.Headers.ContentEncoding);

            // 如果解压失败，使用原始文本
            if (body == null)
            {
                body = Encoding.UTF8.GetString(rawBytes);
            }

            // 处理响应头
            var responseHeaders = new StringBuilder();
            var responseHeadersArray = new Dictionary<string, string>();

            foreach (var header in response.Headers)
            {
                var value = string.Join("; ", header.Value);
                responseHeaders.AppendLine($"{header.Key}: {value}");
                responseHeadersArray[header.Key] = value;
            }

            // 逐条保留全部响应头（含内容头，允许重复键），不影响上面的旧属性输出
            var rawResponseHeaders = new List<KeyValuePair<string, string>>();
            foreach (var header in response.Headers)
            {
                foreach (var value in header.Value)
                    rawResponseHeaders.Add(new KeyValuePair<string, string>(header.Key, value));
            }
            foreach (var header in response.Content.Headers)
            {
                foreach (var value in header.Value)
                    rawResponseHeaders.Add(new KeyValuePair<string, string>(header.Key, value));
            }

            // 处理 Set-Cookie
            var cookieHeaders = new StringBuilder();
            var setCookieValues = new List<string>();
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var cookie in setCookies)
                {
                    setCookieValues.Add(cookie);
                    cookieHeaders.AppendLine($"Set-Cookie: {cookie}");

                    // 更新 Cookie 管理器（只按第一个 '=' 切分，避免值里含 '=' 时被截断）
                    var pair = cookie.Split(';')[0];
                    var separatorIndex = pair.IndexOf('=');
                    if (separatorIndex > 0)
                    {
                        var name = pair.Substring(0, separatorIndex).Trim();
                        var value = pair.Substring(separatorIndex + 1).Trim();

                        if (IsCookieDeletion(cookie))
                            _requestParams.CookieManager.RemoveCookie(name);
                        else
                            _requestParams.CookieManager.SetCookie(name, value);
                    }
                }

                responseHeadersArray["Set-Cookie"] = string.Join("; ", setCookieValues);
            }

            // 填充响应数据
            _responseData = new HttpResponseData
            {
                StatusCode = (int)response.StatusCode,
                RequestHeaders = _requestParams.Headers,
                RequestHeadersArray = _requestParams.HeadersArray,
                ResponseHeaders = responseHeaders.ToString() + cookieHeaders,
                ResponseHeadersArray = responseHeadersArray,
                RawResponseHeaders = rawResponseHeaders,
                RawSetCookieHeaders = setCookieValues,
                Body = body,
                CookieManager = _requestParams.CookieManager,
                Cookie = _requestParams.CookieManager.GetCookieString(),
                rawResult = rawBytes
            };
        }
        /// <summary>
        /// 判断 Set-Cookie 是否表示删除（Max-Age&lt;=0 或 Expires 已过期）
        /// </summary>
        private static bool IsCookieDeletion(string cookie)
        {
            var parts = cookie.Split(';');
            for (int i = 1; i < parts.Length; i++)
            {
                var part = parts[i].Trim();
                if (part.StartsWith("Max-Age=", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(part.Substring(8).Trim(), out var maxAge) && maxAge <= 0)
                        return true;
                }
                else if (part.StartsWith("Expires=", StringComparison.OrdinalIgnoreCase))
                {
                    if (DateTimeOffset.TryParse(part.Substring(8).Trim(), CultureInfo.InvariantCulture,
                            DateTimeStyles.AssumeUniversal, out var expires) && expires <= DateTimeOffset.UtcNow)
                        return true;
                }
            }
            return false;
        }
        // GZIP 解压方法
        private string TryDecompressGzip(byte[] compressedData, ICollection<string> contentEncoding)
        {
            if (compressedData == null || compressedData.Length == 0)
                return null;

            // 检查是否为 GZIP 压缩
            if (contentEncoding != null && contentEncoding.Contains("gzip"))
            {
                try
                {
                    using (var compressedStream = new MemoryStream(compressedData))
                    using (var gzipStream = new GZipStream(compressedStream, CompressionMode.Decompress))
                    using (var resultStream = new MemoryStream())
                    {
                        gzipStream.CopyTo(resultStream);
                        return Encoding.UTF8.GetString(resultStream.ToArray());
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"GZIP解压失败: {ex.Message}");
                    return null;
                }
            }
            return null;
        }
        /// <summary>
        /// 克隆当前实例
        /// </summary>
        /// <returns></returns>
        public HttpRequestClass Clone()
        {
            var clone = new HttpRequestClass();

            // 深拷贝 HttpRequestParameter
            clone._requestParams = new HttpRequestParameter(clone)
            {
                Url = _requestParams.Url,
                Method = _requestParams.Method,
                Data = _requestParams.Data, // 注意：这里假设Data是值类型或已经被正确处理的引用类型
                Headers = _requestParams.Headers,
                Timeout = _requestParams.Timeout,
                Proxy = _requestParams.Proxy,
                ProxyType = _requestParams.ProxyType,
                ProxyUsername = _requestParams.ProxyUsername,
                ProxyPassword = _requestParams.ProxyPassword,
                FollowLocation = _requestParams.FollowLocation,
                CompleteProtocolHeaders = _requestParams.CompleteProtocolHeaders,
                SslVerifyPeer = _requestParams.SslVerifyPeer,
                SslVerifyHost = _requestParams.SslVerifyHost,
                UserAgent = _requestParams.UserAgent
            };

            // 深拷贝 HeadersArray
            if (_requestParams.HeadersArray != null)
            {
                clone._requestParams.HeadersArray = new Dictionary<string, string>();
                foreach (var header in _requestParams.HeadersArray)
                {
                    clone._requestParams.HeadersArray[header.Key] = header.Value;
                }
            }

            // 深拷贝 CookieManager
            var cookieManager = new CookieManager();
            if (_requestParams.CookieManager != null)
            {
                // 假设CookieManager有GetAllCookies方法返回所有cookie的字典
                var allCookies = _requestParams.CookieManager.GetAllCookies();
                if (allCookies != null)
                {
                    cookieManager.SetCookie(allCookies);
                }
            }
            clone.Set_CookieManager(cookieManager);

            return clone;
        }
        public void Dispose()
        {
            // ✅ 空实现（因为不需要特殊资源清理）
            // 或者完全移除Dispose方法
        }
    }
}
