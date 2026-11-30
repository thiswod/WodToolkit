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
    /// 代理类型枚举
    /// </summary>
    public enum ProxyType
    {
        /// <summary>
        /// HTTP/HTTPS 代理
        /// </summary>
        Http,
        /// <summary>
        /// SOCKS4 代理
        /// </summary>
        Socks4,
        /// <summary>
        /// SOCKS5 代理
        /// </summary>
        Socks5
    }
}
