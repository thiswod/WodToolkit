using System;
using System.Text;

namespace WodToolKit.WebSocket
{
    /// <summary>
    /// WebSocket 操作码（RFC6455）
    /// </summary>
    public enum WebSocketOpCode : byte
    {
        /// <summary>续帧</summary>
        Continuation = 0x0,
        /// <summary>文本帧</summary>
        Text = 0x1,
        /// <summary>二进制帧</summary>
        Binary = 0x2,
        /// <summary>关闭帧</summary>
        Close = 0x8,
        /// <summary>Ping 控制帧</summary>
        Ping = 0x9,
        /// <summary>Pong 控制帧</summary>
        Pong = 0xA
    }

    /// <summary>
    /// 单个 WebSocket 帧
    /// </summary>
    public readonly struct WebSocketFrame
    {
        /// <summary>
        /// 创建帧
        /// </summary>
        public WebSocketFrame(WebSocketOpCode opCode, byte[] payload, bool fin, bool masked)
        {
            OpCode = opCode;
            Payload = payload ?? Array.Empty<byte>();
            Fin = fin;
            Masked = masked;
        }

        /// <summary>操作码</summary>
        public WebSocketOpCode OpCode { get; }
        /// <summary>负载数据（已完成去掩码）</summary>
        public byte[] Payload { get; }
        /// <summary>是否为消息的最后一帧</summary>
        public bool Fin { get; }
        /// <summary>接收时该帧是否带掩码</summary>
        public bool Masked { get; }
        /// <summary>负载长度</summary>
        public int PayloadLength => Payload.Length;

        /// <summary>按 UTF8 解码负载</summary>
        public string GetText() => Encoding.UTF8.GetString(Payload);
    }

    /// <summary>
    /// 分片重组后的完整 WebSocket 消息
    /// </summary>
    public sealed class WebSocketMessage
    {
        /// <summary>
        /// 创建消息
        /// </summary>
        public WebSocketMessage(WebSocketOpCode opCode, byte[] payload)
        {
            OpCode = opCode;
            Payload = payload ?? Array.Empty<byte>();
            Text = opCode == WebSocketOpCode.Text ? Encoding.UTF8.GetString(Payload) : null;
        }

        /// <summary>消息类型（Text 或 Binary）</summary>
        public WebSocketOpCode OpCode { get; }
        /// <summary>完整负载</summary>
        public byte[] Payload { get; }
        /// <summary>文本内容（仅 Text 消息，其他为 null）</summary>
        public string? Text { get; }
    }
}
