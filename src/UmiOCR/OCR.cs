using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using WodToolKit.Http;
using WodToolKit.src.Common;

namespace WodToolKit.Ocr.UmiOcr
{
    /// <summary>
    /// 图片 OCR（对应 Umi-OCR /api/ocr 接口）。
    /// 为可选集成，需先启动 Umi-OCR 服务。
    /// </summary>
    public class OCR : UmiOcrBase
    {
        /// <summary>
        /// 初始化图片 OCR 客户端
        /// </summary>
        /// <param name="url">Umi-OCR 服务地址，默认 "http://127.0.0.1:1224"</param>
        public OCR(string? url = "http://127.0.0.1:1224") : base(url) { }

        /// <summary>
        /// 执行 OCR 识别（同步方式，内部调用 <see cref="OcrAsync"/>）
        /// </summary>
        /// <param name="file">图片文件路径</param>
        /// <param name="language">识别语言，默认为 "简体中文"，可选值：简体中文、英文、简体中文+英文 等</param>
        /// <param name="format">输出格式，默认为 "text"（纯文本），可选值：text、json、jsonl</param>
        /// <param name="parser">后处理解析器，默认为 "none"（无），可选值：none、merge_line、merge_line_v2 等</param>
        /// <param name="angle">是否自动检测图片角度，默认为 false（不检测）</param>
        /// <param name="ignoreArea">忽略区域数组，每一项为[[左上角x,y],[右下角x,y]]，默认为空数组</param>
        /// <returns>OCR 识别结果</returns>
        public string Ocr(string file, string language = "简体中文", string format = "text", string parser = "none", bool angle = false, List<int[][]> ignoreArea = null)
        {
            return OcrAsync(file, language, format, parser, angle, ignoreArea, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 执行 OCR 识别（异步方式）
        /// </summary>
        /// <param name="file">图片文件路径</param>
        /// <param name="language">识别语言，默认为 "简体中文"</param>
        /// <param name="format">输出格式，默认为 "text"</param>
        /// <param name="parser">后处理解析器，默认为 "none"</param>
        /// <param name="angle">是否自动检测图片角度，默认为 false</param>
        /// <param name="ignoreArea">忽略区域数组，默认为空数组</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>OCR 识别结果</returns>
        public async Task<string> OcrAsync(string file, string language = "简体中文", string format = "text", string parser = "none", bool angle = false, List<int[][]> ignoreArea = null, CancellationToken cancellationToken = default)
        {
            var http = new HttpRequestClass();
            http.Open($"{UmiUrl}/api/ocr", HttpMethod.Post);

            string base64Img = Common.Base64Encode(file);

            var options = new Dictionary<string, object>
            {
                { "tbpu.parser", parser },
                { "data.format", format }
            };

            // 添加语言参数
            if (!string.IsNullOrEmpty(language))
            {
                options["ocr.language"] = language;
            }

            // 添加角度参数
            options["ocr.angle"] = angle;

            // 添加忽略区域参数
            if (ignoreArea != null && ignoreArea.Count > 0)
            {
                options["ocr.ignoreArea"] = ignoreArea;
            }

            try
            {
                await http.SendAsync(new
                {
                    base64 = base64Img,
                    options = options
                }, cancellationToken).ConfigureAwait(false);

                return http.GetResponse().Body;
            }
            catch (Exception ex)
            {
                throw new Exception("OCR 识别失败: " + ex.Message, ex);
            }
        }
    }
}
