using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace WodToolKit.WebSocket
{
    /// <summary>
    /// RFC6455 帧编解码（内部）
    /// </summary>
    internal static class WebSocketFrameCodec
    {
        /// <summary>
        /// 写入一帧（客户端默认掩码）
        /// </summary>
        internal static async Task WriteFrameAsync(Stream stream, WebSocketOpCode opCode, byte[] payload,
            bool fin, bool mask, CancellationToken cancellationToken)
        {
            payload ??= Array.Empty<byte>();
            int length = payload.Length;

            int extendedLength = length <= 125 ? 0 : (length <= 65535 ? 2 : 8);
            var header = new byte[2 + extendedLength + (mask ? 4 : 0)];
            int index = 0;

            header[index++] = (byte)((fin ? 0x80 : 0x00) | (byte)opCode);

            byte maskBit = (byte)(mask ? 0x80 : 0x00);
            if (length <= 125)
            {
                header[index++] = (byte)(maskBit | (byte)length);
            }
            else if (length <= 65535)
            {
                header[index++] = (byte)(maskBit | 126);
                header[index++] = (byte)(length >> 8);
                header[index++] = (byte)(length & 0xFF);
            }
            else
            {
                header[index++] = (byte)(maskBit | 127);
                ulong value = (ulong)length;
                for (int i = 7; i >= 0; i--)
                    header[index++] = (byte)((value >> (8 * i)) & 0xFF);
            }

            byte[]? maskKey = null;
            if (mask)
            {
                maskKey = new byte[4];
                using (var rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(maskKey);
                }
                Buffer.BlockCopy(maskKey, 0, header, index, 4);
                index += 4;
            }

            await stream.WriteAsync(header, 0, header.Length, cancellationToken).ConfigureAwait(false);

            if (length > 0)
            {
                if (mask)
                {
                    var masked = new byte[length];
                    for (int i = 0; i < length; i++)
                        masked[i] = (byte)(payload[i] ^ maskKey![i % 4]);
                    await stream.WriteAsync(masked, 0, masked.Length, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await stream.WriteAsync(payload, 0, payload.Length, cancellationToken).ConfigureAwait(false);
                }
            }

            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 读取一帧（自动去掩码）
        /// </summary>
        internal static async Task<WebSocketFrame> ReadFrameAsync(Stream stream, int maxPayloadSize,
            CancellationToken cancellationToken)
        {
            int firstByte = await ReadByteAsync(stream, cancellationToken).ConfigureAwait(false);
            int secondByte = await ReadByteAsync(stream, cancellationToken).ConfigureAwait(false);

            bool fin = (firstByte & 0x80) != 0;
            var opCode = (WebSocketOpCode)(firstByte & 0x0F);
            bool masked = (secondByte & 0x80) != 0;
            long payloadLength = secondByte & 0x7F;

            if (payloadLength == 126)
            {
                var extended = new byte[2];
                await ReadExactAsync(stream, extended, cancellationToken).ConfigureAwait(false);
                payloadLength = (extended[0] << 8) | extended[1];
            }
            else if (payloadLength == 127)
            {
                var extended = new byte[8];
                await ReadExactAsync(stream, extended, cancellationToken).ConfigureAwait(false);
                ulong value = 0;
                for (int i = 0; i < 8; i++)
                    value = (value << 8) | extended[i];
                if (value > int.MaxValue)
                    throw new WebSocketClientException(WebSocketFailureStage.Transmitting, "帧负载长度超出支持范围");
                payloadLength = (long)value;
            }

            if (maxPayloadSize > 0 && payloadLength > maxPayloadSize)
                throw new WebSocketClientException(WebSocketFailureStage.Transmitting,
                    $"帧负载长度 {payloadLength} 超过上限 {maxPayloadSize}");

            byte[]? maskKey = null;
            if (masked)
            {
                maskKey = new byte[4];
                await ReadExactAsync(stream, maskKey, cancellationToken).ConfigureAwait(false);
            }

            var payload = new byte[(int)payloadLength];
            if (payloadLength > 0)
                await ReadExactAsync(stream, payload, cancellationToken).ConfigureAwait(false);

            if (masked && payloadLength > 0)
            {
                for (int i = 0; i < payload.Length; i++)
                    payload[i] ^= maskKey![i % 4];
            }

            return new WebSocketFrame(opCode, payload, fin, masked);
        }

        private static async Task<int> ReadByteAsync(Stream stream, CancellationToken cancellationToken)
        {
            var buffer = new byte[1];
            int read = await stream.ReadAsync(buffer, 0, 1, cancellationToken).ConfigureAwait(false);
            if (read == 0)
                throw new WebSocketClientException(WebSocketFailureStage.Transmitting, "连接已被对端关闭");
            return buffer[0];
        }

        private static async Task ReadExactAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
        {
            int offset = 0;
            while (offset < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer, offset, buffer.Length - offset, cancellationToken)
                    .ConfigureAwait(false);
                if (read == 0)
                    throw new WebSocketClientException(WebSocketFailureStage.Transmitting, "连接已被对端关闭");
                offset += read;
            }
        }
    }
}
