using System;

namespace WodToolKit.WebSocket
{
    /// <summary>
    /// 连接建立事件参数
    /// </summary>
    public sealed class WebSocketConnectedEventArgs : EventArgs
    {
        /// <summary>
        /// 创建事件参数
        /// </summary>
        public WebSocketConnectedEventArgs(Uri uri)
        {
            Uri = uri;
        }

        /// <summary>连接地址</summary>
        public Uri Uri { get; }
    }

    /// <summary>
    /// 传输异常事件参数
    /// </summary>
    public sealed class WebSocketErrorEventArgs : EventArgs
    {
        /// <summary>
        /// 创建事件参数
        /// </summary>
        public WebSocketErrorEventArgs(WebSocketFailureStage stage, Exception exception)
        {
            Stage = stage;
            Exception = exception;
        }

        /// <summary>失败阶段</summary>
        public WebSocketFailureStage Stage { get; }
        /// <summary>异常</summary>
        public Exception Exception { get; }
    }

    /// <summary>
    /// 关闭事件参数（收到或发出 Close 帧）
    /// </summary>
    public sealed class WebSocketCloseEventArgs : EventArgs
    {
        /// <summary>
        /// 创建事件参数
        /// </summary>
        public WebSocketCloseEventArgs(ushort statusCode, string? reason, bool isRemote)
        {
            StatusCode = statusCode;
            Reason = reason;
            IsRemote = isRemote;
        }

        /// <summary>关闭状态码</summary>
        public ushort StatusCode { get; }
        /// <summary>关闭原因</summary>
        public string? Reason { get; }
        /// <summary>是否为对端发起（收到 Close 帧）</summary>
        public bool IsRemote { get; }
    }
}
