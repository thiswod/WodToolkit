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
    /// SOCKS 代理实现类（支持 SOCKS4 和 SOCKS5）
    /// </summary>
    internal class SocksWebProxy : IWebProxy
    {
        private readonly string _proxyHost;
        private readonly int _proxyPort;
        private readonly ProxyType _proxyType;
        private readonly ICredentials _credentials;

        public SocksWebProxy(string proxyHost, int proxyPort, ProxyType proxyType, ICredentials credentials = null)
        {
            _proxyHost = proxyHost ?? throw new ArgumentNullException(nameof(proxyHost));
            _proxyPort = proxyPort;
            _proxyType = proxyType;
            _credentials = credentials;
        }

        public ICredentials Credentials
        {
            get => _credentials;
            set { /* SOCKS 代理的凭据在构造时设置 */ }
        }

        public Uri GetProxy(Uri destination)
        {
            return new Uri($"socks://{_proxyHost}:{_proxyPort}");
        }

        public bool IsBypassed(Uri host)
        {
            return false; // 所有请求都通过代理
        }

        /// <summary>
        /// 创建 SOCKS 代理连接（异步建立 TCP 连接，握手阶段带超时）
        /// </summary>
        public static async Task<Socket> CreateSocksConnectionAsync(string proxyHost, int proxyPort, ProxyType proxyType,
            string destinationHost, int destinationPort, string username = null, string password = null,
            CancellationToken cancellationToken = default)
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                socket.SendTimeout = 10000;
                socket.ReceiveTimeout = 10000;

                // 连接代理服务器；取消令牌由 HttpClient.Timeout 触发
                var connectTask = socket.ConnectAsync(proxyHost, proxyPort);
                var completed = await Task.WhenAny(connectTask, Task.Delay(Timeout.Infinite, cancellationToken)).ConfigureAwait(false);
                if (completed != connectTask)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
                await connectTask.ConfigureAwait(false);

                if (proxyType == ProxyType.Socks5)
                {
                    // SOCKS5 握手
                    var authRequired = !string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password);

                    // 发送认证方法
                    var authMethods = new List<byte>();
                    if (authRequired)
                    {
                        authMethods.Add(0x02); // 用户名/密码认证
                    }
                    authMethods.Add(0x00); // 无认证

                    var authRequest = new byte[2 + authMethods.Count];
                    authRequest[0] = 0x05; // SOCKS 版本
                    authRequest[1] = (byte)authMethods.Count;
                    Array.Copy(authMethods.ToArray(), 0, authRequest, 2, authMethods.Count);
                    SendAll(socket, authRequest);

                    // 接收认证方法响应
                    var authResponse = new byte[2];
                    ReceiveExact(socket, authResponse);
                    if (authResponse[0] != 0x05)
                    {
                        throw new Exception("SOCKS5 握手失败：版本不匹配");
                    }

                    // 如果需要认证
                    if (authResponse[1] == 0x02 && authRequired)
                    {
                        // 发送用户名/密码
                        var usernameBytes = Encoding.UTF8.GetBytes(username);
                        var passwordBytes = Encoding.UTF8.GetBytes(password);
                        var credRequest = new byte[3 + usernameBytes.Length + passwordBytes.Length];
                        credRequest[0] = 0x01; // 认证版本
                        credRequest[1] = (byte)usernameBytes.Length;
                        Array.Copy(usernameBytes, 0, credRequest, 2, usernameBytes.Length);
                        credRequest[2 + usernameBytes.Length] = (byte)passwordBytes.Length;
                        Array.Copy(passwordBytes, 0, credRequest, 3 + usernameBytes.Length, passwordBytes.Length);
                        SendAll(socket, credRequest);

                        // 接收认证响应
                        var credResponse = new byte[2];
                        ReceiveExact(socket, credResponse);
                        if (credResponse[1] != 0x00)
                        {
                            throw new Exception("SOCKS5 认证失败");
                        }
                    }
                    else if (authResponse[1] != 0x00)
                    {
                        throw new Exception($"SOCKS5 不支持的认证方法: {authResponse[1]}");
                    }

                    // 发送连接请求
                    var connectRequest = new List<byte> { 0x05, 0x01, 0x00 }; // VER, CMD, RSV

                    // 解析目标地址
                    if (IPAddress.TryParse(destinationHost, out var ipAddress))
                    {
                        // IP 地址
                        connectRequest.Add(0x01); // ATYP = IPv4
                        connectRequest.AddRange(ipAddress.GetAddressBytes());
                    }
                    else
                    {
                        // 域名
                        var hostBytes = Encoding.UTF8.GetBytes(destinationHost);
                        connectRequest.Add(0x03); // ATYP = 域名
                        connectRequest.Add((byte)hostBytes.Length);
                        connectRequest.AddRange(hostBytes);
                    }

                    // 端口（大端序）
                    connectRequest.Add((byte)(destinationPort >> 8));
                    connectRequest.Add((byte)(destinationPort & 0xFF));

                    SendAll(socket, connectRequest.ToArray());

                    // 接收连接响应（长度取决于 ATYP）
                    var connectHead = new byte[4];
                    ReceiveExact(socket, connectHead);
                    if (connectHead[0] != 0x05 || connectHead[1] != 0x00)
                    {
                        throw new Exception($"SOCKS5 连接失败: {connectHead[1]}");
                    }

                    int addrLength;
                    if (connectHead[3] == 0x01)
                    {
                        addrLength = 4;
                    }
                    else if (connectHead[3] == 0x04)
                    {
                        addrLength = 16;
                    }
                    else
                    {
                        var lengthBuffer = new byte[1];
                        ReceiveExact(socket, lengthBuffer);
                        addrLength = lengthBuffer[0];
                    }

                    var connectTail = new byte[addrLength + 2];
                    ReceiveExact(socket, connectTail);
                }
                else if (proxyType == ProxyType.Socks4)
                {
                    // SOCKS4 连接
                    var connectRequest = new List<byte>();

                    // 命令和端口
                    connectRequest.Add(0x04); // SOCKS 版本
                    connectRequest.Add(0x01); // CONNECT 命令
                    connectRequest.Add((byte)(destinationPort >> 8)); // 端口高字节
                    connectRequest.Add((byte)(destinationPort & 0xFF)); // 端口低字节

                    // IP 地址或域名（SOCKS4a：域名要放在 USERID 结束符之后）
                    var isIpAddress = IPAddress.TryParse(destinationHost, out var ipAddress);
                    if (isIpAddress)
                    {
                        connectRequest.AddRange(ipAddress.GetAddressBytes());
                    }
                    else
                    {
                        // SOCKS4a 支持域名：IP 字段填 0.0.0.1
                        connectRequest.Add(0x00);
                        connectRequest.Add(0x00);
                        connectRequest.Add(0x00);
                        connectRequest.Add(0x01);
                    }

                    // 用户名（如果提供）
                    if (!string.IsNullOrEmpty(username))
                    {
                        var usernameBytes = Encoding.UTF8.GetBytes(username);
                        connectRequest.AddRange(usernameBytes);
                    }
                    connectRequest.Add(0x00); // USERID 结束符

                    // 如果是域名，在 USERID 结束后追加域名和结束符
                    if (!isIpAddress)
                    {
                        var hostBytes = Encoding.UTF8.GetBytes(destinationHost);
                        connectRequest.AddRange(hostBytes);
                        connectRequest.Add(0x00); // 域名结束符
                    }

                    SendAll(socket, connectRequest.ToArray());

                    // 接收连接响应
                    var connectResponse = new byte[8];
                    ReceiveExact(socket, connectResponse);
                    if (connectResponse[0] != 0x00 || connectResponse[1] != 0x5A)
                    {
                        throw new Exception($"SOCKS4 连接失败: {connectResponse[1]}");
                    }
                }

                return socket;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        private static void SendAll(Socket socket, byte[] data)
        {
            var offset = 0;
            while (offset < data.Length)
            {
                var sent = socket.Send(data, offset, data.Length - offset, SocketFlags.None);
                if (sent <= 0)
                    throw new IOException("SOCKS 代理连接已关闭");
                offset += sent;
            }
        }

        private static void ReceiveExact(Socket socket, byte[] buffer)
        {
            var offset = 0;
            while (offset < buffer.Length)
            {
                var received = socket.Receive(buffer, offset, buffer.Length - offset, SocketFlags.None);
                if (received <= 0)
                    throw new IOException("SOCKS 代理连接已关闭");
                offset += received;
            }
        }
    }
}
