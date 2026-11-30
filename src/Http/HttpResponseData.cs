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
    /// HTTP 响应数据（PHP 库的 C# 实现）
    /// </summary>
    public class HttpResponseData
    {
        /// <summary>
        /// HTTP 状态码
        /// </summary>
        public int StatusCode { get; set; }
        /// <summary>
        /// 请求头字符串
        /// </summary>
        public string RequestHeaders { get; set; }
        /// <summary>
        /// 请求头字典
        /// </summary>
        public Dictionary<string, string> RequestHeadersArray { get; set; }
        /// <summary>
        /// 响应头字符串
        /// </summary>
        public string ResponseHeaders { get; set; }
        /// <summary>
        /// 响应头字典
        /// </summary>
        public Dictionary<string, string> ResponseHeadersArray { get; set; }
        /// <summary>
        /// 响应体字符串
        /// </summary>
        public string Body { get; set; }
        /// <summary>
        /// Cookie 管理器
        /// </summary>
        public CookieManager CookieManager { get; set; }
        /// <summary>
        /// 原始数据
        /// </summary>
        public byte[] rawResult { get; set; }
        /// <summary>
        /// 响应头 Cookie 字符串
        /// </summary>
        public string Cookie { get; set; }
        /// <summary>
        /// 全部响应头（逐条保留，允许重复键；包含响应头与内容头）
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, string>> RawResponseHeaders { get; internal set; }
            = Array.Empty<KeyValuePair<string, string>>();
        /// <summary>
        /// 每条原始 Set-Cookie 头值（逐条，未合并）
        /// </summary>
        public IReadOnlyList<string> RawSetCookieHeaders { get; internal set; }
            = Array.Empty<string>();
    }
}
