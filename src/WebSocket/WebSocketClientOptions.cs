using System;
using System.Collections.Generic;
using WodToolKit.Http;

namespace WodToolKit.WebSocket
{
    /// <summary>
    /// WebSocket 客户端选项
    /// </summary>
    public sealed class WebSocketClientOptions
    {
        /// <summary>
        /// 握手超时（覆盖 TCP/代理隧道/TLS/HTTP 升级全过程），默认 15 秒
        /// </summary>
        public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(15);

        /// <summary>
        /// 握手时附加的自定义请求头（Cookie、User-Agent、Origin、Authorization 等）
        /// </summary>
        public IDictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 代理类型（仅支持 Socks4 / Socks5）
        /// </summary>
        public ProxyType ProxyType { get; set; } = ProxyType.Socks5;

        /// <summary>
        /// 代理主机；为空表示直连
        /// </summary>
        public string? ProxyHost { get; set; }

        /// <summary>
        /// 代理端口
        /// </summary>
        public int ProxyPort { get; set; }

        /// <summary>
        /// 代理用户名
        /// </summary>
        public string? ProxyUsername { get; set; }

        /// <summary>
        /// 代理密码
        /// </summary>
        public string? ProxyPassword { get; set; }

        /// <summary>
        /// 是否校验服务端证书，默认 true
        /// </summary>
        public bool SslVerifyPeer { get; set; } = true;

        /// <summary>
        /// 单个帧负载上限（字节），默认 64MB；&lt;=0 表示不限制
        /// </summary>
        public int MaxFramePayloadSize { get; set; } = 64 * 1024 * 1024;

        /// <summary>
        /// 是否配置了代理
        /// </summary>
        internal bool HasProxy => !string.IsNullOrEmpty(ProxyHost) && ProxyPort > 0;
    }
}
