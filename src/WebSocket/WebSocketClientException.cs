using System;

namespace WodToolKit.WebSocket
{
    /// <summary>
    /// WebSocket 失败阶段
    /// </summary>
    public enum WebSocketFailureStage
    {
        /// <summary>连接中（TCP 或代理隧道）</summary>
        Connecting,
        /// <summary>握手中（TLS 或 HTTP 升级）</summary>
        Handshaking,
        /// <summary>传输中（帧收发）</summary>
        Transmitting
    }

    /// <summary>
    /// WebSocket 客户端异常，带失败阶段信息
    /// </summary>
    public class WebSocketClientException : Exception
    {
        /// <summary>
        /// 创建异常
        /// </summary>
        public WebSocketClientException(WebSocketFailureStage stage, string message)
            : base(message)
        {
            Stage = stage;
        }

        /// <summary>
        /// 创建异常
        /// </summary>
        public WebSocketClientException(WebSocketFailureStage stage, string message, Exception innerException)
            : base(message, innerException)
        {
            Stage = stage;
        }

        /// <summary>失败阶段</summary>
        public WebSocketFailureStage Stage { get; }
    }
}
