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
    /// HTTP 请求类
    /// </summary>
    public partial class HttpRequestClass : IDisposable
    {
        // 添加锁对象
        private readonly object _lock = new object();

        private HttpRequestParameter _requestParams;
        private HttpResponseData _responseData = new HttpResponseData();

        // 存储临时请求头的字典
        private readonly Dictionary<string, string> _temporaryHeaders = new Dictionary<string, string>();


        public HttpRequestClass(string url = null, HttpMethod method = null, CookieManager cookieManager = null)
        {
            _requestParams = new HttpRequestParameter(this)
            {
                Url = url,
                Method = method ?? HttpMethod.Get
            };

            if (cookieManager != null)
                BindCookie(ref cookieManager);
        }
        public HttpRequestClass SetTimeout(int timeout = 30)
        {
            _requestParams.Timeout = timeout;
            return this;
        }
        /// <summary>
        /// 绑定外部 Cookie 管理器
        /// </summary>
        public HttpRequestClass BindCookie(ref CookieManager cookieManager)
        {
            if (cookieManager != null)
                _requestParams.CookieManager = cookieManager;
            return this;
        }

        /// <summary>
        /// 获取请求参数对象
        /// </summary>
        public HttpRequestParameter Set() => _requestParams;

        /// <summary>
        /// 设置请求 URL 和方法
        /// </summary>
        public HttpRequestClass Open(string url, HttpMethod method = null)
        {
            lock (_lock)
            {
                _requestParams.Url = url;
                _requestParams.Method = method ?? HttpMethod.Get;
            }
            return this;
        }

        /// <summary>
        /// 设置 SSL 验证
        /// </summary>
        public HttpRequestClass SetSslVerification(bool verifyPeer = true, bool verifyHost = true)
        {
            _requestParams.SslVerifyPeer = verifyPeer;
            _requestParams.SslVerifyHost = verifyHost;
            return this;
        }

        /// <summary>
        /// 设置 UserAgent
        /// </summary>
        public HttpRequestClass SetUserAgent(string userAgent)
        {
            _requestParams.UserAgent = userAgent;
            return this;
        }

        /// <summary>
        /// 设置 Cookie 字符串
        /// </summary>
        public HttpRequestClass SetCookieString(string cookie)
        {
            _requestParams.CookieManager.SetCookie(cookie);
            return this;
        }

        /// <summary>
        /// 设置代理（HTTP/HTTPS 代理）
        /// </summary>
        public HttpRequestClass SetProxy(string ip = "", string user = "", string pwd = "")
        {
            _requestParams.Proxy = ip;
            _requestParams.ProxyType = ProxyType.Http;
            _requestParams.ProxyUsername = user;
            _requestParams.ProxyPassword = pwd;
            return this;
        }
        /// <summary>
        /// 设置代理（支持 HTTP/HTTPS、SOCKS4 和 SOCKS5）
        /// </summary>
        /// <param name="proxyType">代理类型（Http、Socks4 或 Socks5）</param>
        /// <param name="host">代理服务器地址（不含协议前缀）</param>
        /// <param name="port">代理服务器端口</param>
        /// <param name="user">代理用户名（可选，HTTP 和 SOCKS5 支持）</param>
        /// <param name="pwd">代理密码（可选，HTTP 和 SOCKS5 支持）</param>
        /// <returns>当前 HttpRequestClass 实例（用于链式调用）</returns>
        public HttpRequestClass SetProxy(ProxyType proxyType, string host, int port, string user = "", string pwd = "")
        {
            if (string.IsNullOrEmpty(host))
            {
                throw new ArgumentException("代理服务器地址不能为空", nameof(host));
            }

            _requestParams.ProxyType = proxyType;

            // 根据代理类型设置代理地址格式
            if (proxyType == ProxyType.Http)
            {
                // HTTP 代理需要完整的 URL 格式
                _requestParams.Proxy = $"http://{host}:{port}";
            }
            else
            {
                // SOCKS 代理使用 host:port 格式
                _requestParams.Proxy = $"{host}:{port}";
            }

            _requestParams.ProxyUsername = user;
            _requestParams.ProxyPassword = pwd;
            return this;
        }
        /// <summary>
        /// 取消代理设置（适用于需要临时禁用代理的场景）
        /// </summary>
        public HttpRequestClass RemoveProxy()
        {
            _requestParams.Proxy = null;
            _requestParams.ProxyUsername = null;
            _requestParams.ProxyPassword = null;
            return this;
        }
        /// <summary>
        /// 获取 Cookie 管理器
        /// </summary>
        public CookieManager CookieManager() => _requestParams.CookieManager;
        /// <summary>
        /// 设置 Cookie 管理器
        /// </summary>
        /// <param name="_"></param>
        /// <returns></returns>
        public CookieManager Set_CookieManager(CookieManager _)
        {
            _requestParams.CookieManager = _;
            return _requestParams.CookieManager;
        }

        // <summary>
        /// 发送 HTTP 请求（支持 object 和 string 类型参数）
        /// </summary>
        public HttpRequestClass Send(object data = null)
        {
            lock (_lock)
            {
                // 支持string类型的数据直接传入
                if (data is string stringData)
                {
                    // 特殊处理：当data是string时，保留原始行为
                    return SendString(stringData);
                }
            }


            return SendCoreAsync(data, CancellationToken.None).GetAwaiter().GetResult();
        }
        /// <summary>
        /// 发送 HTTP 请求（支持 string 类型参数）
        /// </summary>
        public HttpRequestClass Send(string content)
        {
            // 同步入口：阻塞等待异步核心执行完成，避免持锁阻塞导致异步续体死锁
            return SendCoreAsync(content, CancellationToken.None).GetAwaiter().GetResult();
        }
        /// <summary>
        /// 异步发送 HTTP 请求
        /// </summary>
        public async Task<HttpRequestClass> SendAsync(object data = null, CancellationToken ct = default)
        {
            return await SendCoreAsync(data, ct).ConfigureAwait(false);
        }
        /// <summary>
        /// 发送字符串类型请求体（与Send方法兼容）
        /// </summary>
        public HttpRequestClass SendString(string content)
        {
            // 调用Send(string)方法实现
            return Send(content);
        }
        // 核心发送方法（异步）
        private async Task<HttpRequestClass> SendCoreAsync(object data, CancellationToken ct)
        {
            try
            {
                // 验证URL格式（可取消注释）
                // if (string.IsNullOrEmpty(_requestParams.Url) || !Uri.IsWellFormedUriString(_requestParams.Url, UriKind.Absolute))
                //     throw new ArgumentException("Invalid or missing URL");

                // 初始化响应数据
                _responseData = new HttpResponseData();
                _responseData.CookieManager = _requestParams.CookieManager;

                // 创建请求消息
                var request = CreateRequest();

                // 设置请求内容（智能处理普通数据和文件上传）
                SetRequestContent(request, data);

                // 请求头必须在内容创建之后设置，Content-Type 等内容头才能落到 request.Content.Headers
                SetRequestHeaders(request);

                // 检查是否使用 SOCKS 代理
                if (!string.IsNullOrEmpty(_requestParams.Proxy) && 
                    (_requestParams.ProxyType == ProxyType.Socks4 || _requestParams.ProxyType == ProxyType.Socks5))
                {
                    // 使用 SOCKS 代理
                    return await ExecuteRequestWithSocksAsync(request, ct).ConfigureAwait(false);
                }
                else
                {
                    // 使用标准 HTTP 代理或直连
                    using var handler = new HttpClientHandler();
                    ConfigureHandler(handler);

                    // 创建HTTP客户端
                    using var client = new HttpClient(handler);
                    ConfigureClient(client);  // 配置客户端参数（超时、UA等）

                    // 执行请求并处理响应
                    return await ExecuteRequestAsync(client, request, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                // 请求初始化阶段（URL 解析、Handler 配置等）出错时同样返回错误响应
                CreateErrorResponse(ex);
                return this;
            }
            finally
            {
                // 无论请求成功失败，每次请求后立即清除临时头
                lock (_lock)
                {
                    _temporaryHeaders.Clear();
                }

                // 清除文件流（如果有）
                foreach (var file in _requestParams.Files)
                {
                    file.FileStream?.Dispose();
                }
                _requestParams.Files.Clear();
            }
        }

        /// <summary>
        /// 使用 SOCKS 代理执行请求
        /// </summary>
        private async Task<HttpRequestClass> ExecuteRequestWithSocksAsync(HttpRequestMessage request, CancellationToken ct)
        {
            try
            {
                // 解析代理地址（SetProxy 对 SOCKS 存的是 host:port，不能直接用 Uri 解析）
                ParseSocksProxy(_requestParams.Proxy, out var proxyHost, out var proxyPort);

                // 创建 SOCKS Handler
                using var handler = new SocksHttpMessageHandler(
                    proxyHost, proxyPort, _requestParams.ProxyType,
                    _requestParams.ProxyUsername, _requestParams.ProxyPassword,
                    _requestParams.FollowLocation, _requestParams.SslVerifyPeer);

                // 创建 HTTP 客户端
                using var client = new HttpClient(handler);
                ConfigureClient(client);

                // 执行请求
                return await ExecuteRequestAsync(client, request, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                CreateErrorResponse(ex);
                return this;
            }
        }

        /// <summary>
        /// 解析 SOCKS 代理地址，支持 host:port 和 socks5://host:port 两种写法
        /// </summary>
        private static void ParseSocksProxy(string proxy, out string host, out int port)
        {
            host = proxy;
            port = 1080;

            if (Uri.TryCreate(proxy, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) && uri.Port > 0)
            {
                host = uri.Host;
                port = uri.Port;
                return;
            }

            var colonIndex = proxy.LastIndexOf(':');
            if (colonIndex > 0 && int.TryParse(proxy.Substring(colonIndex + 1), out var parsedPort))
            {
                host = proxy.Substring(0, colonIndex);
                port = parsedPort;
            }
        }

        /// <summary>
        /// 获取响应数据
        /// </summary>
        public HttpResponseData GetResponse() => _responseData;

        private void ConfigureHandler(HttpClientHandler handler)
        {
            handler.UseCookies = false;
            handler.AllowAutoRedirect = _requestParams.FollowLocation;

            // ✅ 添加自动解压支持（GZIP 和 DEFLATE）
            //handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            // 唯一的代理设置代码块
            if (!string.IsNullOrEmpty(_requestParams.Proxy))
            {
                handler.UseProxy = true;
                handler.Proxy = new WebProxy(_requestParams.Proxy)
                {
                    Credentials = new NetworkCredential(
                        _requestParams.ProxyUsername,
                        _requestParams.ProxyPassword)
                };
            }
            else
            {
                // 确保代理被禁用
                handler.UseProxy = false;
            }

            // SSL验证设置
            if (!_requestParams.SslVerifyPeer)
            {
                // 警告：禁用SSL证书验证存在安全风险
                // 仅在明确需要的情况下使用此选项（例如测试环境）
                handler.ServerCertificateCustomValidationCallback = (sender, cert, chain, sslPolicyErrors) =>
                {
                    // 记录SSL验证被禁用的信息
                    Debug.WriteLine("Warning: SSL certificate validation is disabled. This is insecure in production environments.");
                    return true; // 仍然接受所有证书，但添加了警告
                };
            }
        }

        // 存储临时请求头的字典

        /// <summary>
        /// 设置临时请求头（仅对下一次请求有效）
        /// </summary>
        public HttpRequestClass SetTemporaryHeader(string name, string value)
        {
            lock (_lock)
            {
                if (string.IsNullOrEmpty(value))
                {
                    // 值为空时移除该头
                    if (_temporaryHeaders.ContainsKey(name))
                    {
                        _temporaryHeaders.Remove(name);
                    }
                }
                else
                {
                    _temporaryHeaders[name] = value;
                }
            }
            return this;
        }
    }
}
