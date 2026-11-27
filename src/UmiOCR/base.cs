using System;

namespace WodToolKit.Ocr.UmiOcr
{
    /// <summary>
    /// Umi-OCR 客户端基类。
    /// Umi-OCR 是一个独立的 OCR 服务程序，本模块为可选集成，使用前需先启动该服务（默认 http://127.0.0.1:1224）。
    /// </summary>
    public class UmiOcrBase
    {
        /// <summary>
        /// Umi-OCR 服务地址
        /// </summary>
        public string UmiUrl { get; set; }

        /// <summary>
        /// 初始化 Umi-OCR 客户端
        /// </summary>
        /// <param name="url">Umi-OCR 服务地址，默认 "http://127.0.0.1:1224"</param>
        public UmiOcrBase(string? url = "http://127.0.0.1:1224")
        {
            UmiUrl = url ?? "http://127.0.0.1:1224";
        }
    }
}
