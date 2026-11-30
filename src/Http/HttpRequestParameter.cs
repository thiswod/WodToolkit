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
    /// HTTP 请求参数（PHP 库的 C# 实现）
    /// </summary>
    public class HttpRequestParameter
    {
        private readonly HttpRequestClass _parent;
        /// <summary>
        /// 要上传的文件列表
        /// </summary>
        public List<FileUploadContent> Files { get; } = new List<FileUploadContent>();
        /// <summary>
        /// 请求 URL
        /// </summary>
        public string Url { get; set; }
        /// <summary>
        /// HTTP 请求方法（默认 Get）
        /// </summary>
        public HttpMethod Method { get; set; } = HttpMethod.Get;
        /// <summary>
        /// 请求数据对象
        /// </summary>
        public object Data { get; set; }
        /// <summary>
        /// 请求头字符串
        /// </summary>
        public string Headers { get; set; }
        /// <summary>
        /// 请求头字典数组
        /// </summary>
        public Dictionary<string, string> HeadersArray { get; set; } = new Dictionary<string, string>();
        /// <summary>
        /// Cookie 管理器
        /// </summary>
        public CookieManager CookieManager { get; set; } = new CookieManager();
        /// <summary>
        /// 请求超时时间（单位：秒，默认 15）
        /// </summary>
        public int Timeout { get; set; } = 15;
        /// <summary>
        /// 代理服务器地址
        /// </summary>
        public string Proxy { get; set; }
        /// <summary>
        /// 代理类型（默认 HTTP）
        /// </summary>
        public ProxyType ProxyType { get; set; } = ProxyType.Http;
        /// <summary>
        /// 代理服务器用户名
        /// </summary>
        public string ProxyUsername { get; set; }
        /// <summary>
        /// 代理服务器密码
        /// </summary>
        public string ProxyPassword { get; set; }
        /// <summary>
        /// 是否跟随重定向 (默认 true) (false: 不跟随重定向)
        /// </summary>
        public bool FollowLocation { get; set; }
        /// <summary>
        /// 是否完整协议头（默认 true）
        /// </summary>
        public bool CompleteProtocolHeaders { get; set; } = true;
        /// <summary>
        /// 是否验证 SSL 证书对等性
        /// </summary>
        public bool SslVerifyPeer { get; set; }
        /// <summary>
        /// 是否验证 SSL 主机名
        /// </summary>
        public bool SslVerifyHost { get; set; }
        /// <summary>
        /// User-Agent 字符串
        /// </summary>
        public string UserAgent { get; set; }

        public HttpRequestParameter(HttpRequestClass parent)
        {
            _parent = parent;
        }

        public HttpRequestClass Set() => _parent;
        public HttpRequestClass Send(object data = null) => _parent.Send(data);
    }
}
