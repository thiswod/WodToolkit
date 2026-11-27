using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using WodToolKit.Http;

namespace WodToolKit.Ocr.UmiOcr
{
    /// <summary>
    /// 文档识别（如 PDF，对应 Umi-OCR /api/doc 系列接口）。
    /// 为可选集成，需先启动 Umi-OCR 服务。
    /// </summary>
    public class Doc : UmiOcrBase
    {
        /// <summary>
        /// 初始化文档 OCR 客户端
        /// </summary>
        /// <param name="url">Umi-OCR 服务地址，默认 "http://127.0.0.1:1224"</param>
        public Doc(string? url = "http://127.0.0.1:1224") : base(url) { }

        /// <summary>
        /// 文档任务状态结果（对应 /api/doc/result 返回结构）
        /// 文档结构参考 Umi-OCR 官方文档：https://github.com/hiroi-sora/Umi-OCR/blob/main/docs/http/api_doc.md
        /// </summary>
        public class DocTaskResult
        {
            /// <summary>
            /// 状态码，100 表示成功
            /// </summary>
            [JsonPropertyName("code")]
            public int Code { get; set; }

            /// <summary>
            /// 数据字段：
            /// - 成功时：为识别结果（字符串或结构化内容，取决于 format / is_data）
            /// - 失败时：为错误原因
            /// </summary>
            [JsonPropertyName("data")]
            public object Data { get; set; }

            /// <summary>
            /// 已识别完成的页数
            /// </summary>
            [JsonPropertyName("processed_count")]
            public int? ProcessedCount { get; set; }

            /// <summary>
            /// 总页数
            /// </summary>
            [JsonPropertyName("pages_count")]
            public int? PagesCount { get; set; }

            /// <summary>
            /// 是否已结束（成功或失败）
            /// </summary>
            [JsonPropertyName("is_done")]
            public bool? IsDone { get; set; }

            /// <summary>
            /// 任务状态：waiting / running / success / failure
            /// </summary>
            [JsonPropertyName("state")]
            public string State { get; set; }

            /// <summary>
            /// 失败时的原因
            /// </summary>
            [JsonPropertyName("message")]
            public string Message { get; set; }
        }

        /// <summary>
        /// 生成下载链接的结果
        /// </summary>
        public class DocDownloadResult
        {
            /// <summary>
            /// 下载链接
            /// </summary>
            public string DownloadUrl { get; set; }

            /// <summary>
            /// 文件名
            /// </summary>
            public string FileName { get; set; }
        }

        /// <summary>
        /// 文档识别结果
        /// </summary>
        public class DocRecognizeResult
        {
            /// <summary>
            /// 任务ID
            /// </summary>
            public string TaskId { get; set; }

            /// <summary>
            /// 下载链接
            /// </summary>
            public string DownloadUrl { get; set; }

            /// <summary>
            /// 保存的文件路径（如果执行了下载）
            /// </summary>
            public string SavedFilePath { get; set; }

            /// <summary>
            /// 识别结果文本（format = "text" 时有值）
            /// </summary>
            public string TextContent { get; set; }
        }

        /// <summary>
        /// Umi-OCR 通用响应 { code, data, name }
        /// </summary>
        private class ApiResponse
        {
            [JsonPropertyName("code")]
            public int Code { get; set; }

            [JsonPropertyName("data")]
            public JsonElement Data { get; set; }

            [JsonPropertyName("name")]
            public string Name { get; set; }
        }

        private static string GetDataText(ApiResponse result)
        {
            if (result == null)
                return null;

            var data = result.Data;
            if (data.ValueKind == JsonValueKind.String)
                return data.GetString();
            if (data.ValueKind == JsonValueKind.Undefined || data.ValueKind == JsonValueKind.Null)
                return null;

            return data.ToString();
        }

        /// <summary>
        /// 获取文档识别参数定义（同步方式，内部调用 <see cref="GetOptionsAsync"/>）
        /// </summary>
        /// <returns>参数定义的 JSON 字符串</returns>
        public string GetOptions()
        {
            return GetOptionsAsync(CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 获取文档识别参数定义（异步方式）
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>参数定义的 JSON 字符串</returns>
        public async Task<string> GetOptionsAsync(CancellationToken cancellationToken = default)
        {
            var http = new HttpRequestClass();
            http.Open($"{UmiUrl}/api/doc/get_options", HttpMethod.Get);

            try
            {
                await http.SendAsync(null, cancellationToken).ConfigureAwait(false);
                return http.GetResponse().Body;
            }
            catch (Exception ex)
            {
                throw new Exception("获取参数定义失败: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// 上传文档文件，启动识别任务（同步方式，内部调用 <see cref="UploadAsync"/>）
        /// </summary>
        /// <param name="filePath">文档文件路径（PDF 等）</param>
        /// <param name="options">配置参数字典（可选）</param>
        /// <returns>任务ID</returns>
        public string Upload(string filePath, Dictionary<string, object> options = null)
        {
            return UploadAsync(filePath, options, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 上传文档文件，启动识别任务（异步方式）
        /// </summary>
        /// <param name="filePath">文档文件路径（PDF 等）</param>
        /// <param name="options">配置参数字典（可选）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>任务ID</returns>
        public async Task<string> UploadAsync(string filePath, Dictionary<string, object> options = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                throw new FileNotFoundException($"文件不存在: {filePath}");
            }

            // 额外做一次扩展名检查，避免 Umi-OCR 报空扩展名错误
            var ext = Path.GetExtension(filePath);
            if (string.IsNullOrWhiteSpace(ext))
            {
                throw new Exception("上传文档失败：文件没有扩展名，Umi-OCR 只能识别带有扩展名的文件（如 .pdf）。");
            }

            var http = new HttpRequestClass();
            http.Open($"{UmiUrl}/api/doc/upload", HttpMethod.Post);

            // 显式指定一个简单的英文文件名，避免某些情况下服务端解析不到扩展名
            var safeFileName = "document" + ext;
            http.AddFile("file", filePath, null, safeFileName);

            // 添加配置参数（如果有）
            Dictionary<string, string> formData = null;
            if (options != null && options.Count > 0)
            {
                formData = new Dictionary<string, string>
                {
                    { "json", JsonSerializer.Serialize(options) }
                };
            }

            try
            {
                await http.SendAsync(formData, cancellationToken).ConfigureAwait(false);

                var response = http.GetResponse();
                var result = JsonSerializer.Deserialize<ApiResponse>(response.Body);

                if (result != null && result.Code == 100)
                {
                    return GetDataText(result);
                }

                throw new Exception($"上传失败: {GetDataText(result)}");
            }
            catch (Exception ex)
            {
                throw new Exception("上传文档失败: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// 查询任务状态（同步方式，内部调用 <see cref="GetResultAsync"/>）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <param name="isData">是否返回识别结果，默认 false</param>
        /// <param name="isUnread">是否只返回未读结果，默认 true</param>
        /// <param name="format">返回格式，"dict"（默认）或 "text"</param>
        /// <returns><see cref="DocTaskResult"/> 任务状态信息</returns>
        public DocTaskResult GetResult(string taskId, bool isData = false, bool isUnread = true, string format = "dict")
        {
            return GetResultAsync(taskId, isData, isUnread, format, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 查询任务状态（异步方式）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <param name="isData">是否返回识别结果，默认 false</param>
        /// <param name="isUnread">是否只返回未读结果，默认 true</param>
        /// <param name="format">返回格式，"dict"（默认）或 "text"</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns><see cref="DocTaskResult"/> 任务状态信息</returns>
        public async Task<DocTaskResult> GetResultAsync(string taskId, bool isData = false, bool isUnread = true, string format = "dict", CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(taskId))
            {
                throw new ArgumentException("任务ID不能为空");
            }

            var http = new HttpRequestClass();
            http.Open($"{UmiUrl}/api/doc/result", HttpMethod.Post);

            var requestData = new Dictionary<string, object>
            {
                { "id", taskId },
                { "is_data", isData },
                { "is_unread", isUnread },
                { "format", format }
            };

            try
            {
                await http.SendAsync(requestData, cancellationToken).ConfigureAwait(false);

                var response = http.GetResponse();
                if (string.IsNullOrWhiteSpace(response.Body))
                {
                    throw new Exception("查询失败: 响应为空");
                }

                var result = JsonSerializer.Deserialize<DocTaskResult>(response.Body);
                if (result == null)
                {
                    throw new Exception("查询失败: 无法解析响应");
                }

                if (result.Code == 100)
                {
                    return result;
                }

                throw new Exception($"查询失败: {result.Data}");
            }
            catch (Exception ex)
            {
                throw new Exception("查询任务状态失败: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// 等待任务完成（轮询方式，同步包装 <see cref="WaitForCompletionAsync"/>）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <param name="pollInterval">轮询间隔（毫秒），默认 1000</param>
        /// <param name="timeout">超时时间（毫秒），默认 300000（5分钟）</param>
        /// <returns>任务完成后的结果（不强制包含识别内容）</returns>
        public DocTaskResult WaitForCompletion(string taskId, int pollInterval = 1000, int timeout = 300000)
        {
            return WaitForCompletionAsync(taskId, pollInterval, timeout, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 等待任务完成（轮询方式，异步）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <param name="pollInterval">轮询间隔（毫秒），默认 1000</param>
        /// <param name="timeout">超时时间（毫秒），默认 300000（5分钟）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>任务完成后的结果（不强制包含识别内容）</returns>
        public async Task<DocTaskResult> WaitForCompletionAsync(string taskId, int pollInterval = 1000, int timeout = 300000, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(taskId))
            {
                throw new ArgumentException("任务ID不能为空");
            }

            var startTime = DateTime.UtcNow;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var result = await GetResultAsync(taskId, isData: false, cancellationToken: cancellationToken).ConfigureAwait(false);

                // 检查是否完成
                if (result.IsDone == true)
                {
                    if (string.Equals(result.State, "success", StringComparison.OrdinalIgnoreCase))
                    {
                        return result;
                    }

                    if (string.Equals(result.State, "failure", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new Exception($"任务失败: {result.Message ?? "未知错误"}");
                    }
                }

                // 检查超时
                if ((DateTime.UtcNow - startTime).TotalMilliseconds > timeout)
                {
                    throw new TimeoutException("任务执行超时");
                }

                // 等待后继续轮询
                await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// 生成目标文件并获取下载链接（同步方式，内部调用 <see cref="DownloadAsync"/>）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <param name="fileTypes">文件类型数组，可选值：pdfLayered（双层PDF）、pdfOneLayer（单层PDF）、txt、txtPlain、jsonl、csv</param>
        /// <param name="ignoreBlank">是否忽略空页，默认 true</param>
        /// <returns>包含下载链接和文件名的结果</returns>
        public DocDownloadResult Download(string taskId, List<string> fileTypes = null, bool ignoreBlank = true)
        {
            return DownloadAsync(taskId, fileTypes, ignoreBlank, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 生成目标文件并获取下载链接（异步方式）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <param name="fileTypes">文件类型数组，可选值：pdfLayered（双层PDF）、pdfOneLayer（单层PDF）、txt、txtPlain、jsonl、csv</param>
        /// <param name="ignoreBlank">是否忽略空页，默认 true</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含下载链接和文件名的结果</returns>
        public async Task<DocDownloadResult> DownloadAsync(string taskId, List<string> fileTypes = null, bool ignoreBlank = true, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(taskId))
            {
                throw new ArgumentException("任务ID不能为空");
            }

            if (fileTypes == null || fileTypes.Count == 0)
            {
                fileTypes = new List<string> { "pdfLayered" };
            }

            var http = new HttpRequestClass();
            http.Open($"{UmiUrl}/api/doc/download", HttpMethod.Post);

            var requestData = new Dictionary<string, object>
            {
                { "id", taskId },
                { "file_types", fileTypes },
                { "ignore_blank", ignoreBlank }
            };

            try
            {
                await http.SendAsync(requestData, cancellationToken).ConfigureAwait(false);

                var response = http.GetResponse();
                var result = JsonSerializer.Deserialize<ApiResponse>(response.Body);

                if (result != null && result.Code == 100)
                {
                    return new DocDownloadResult
                    {
                        DownloadUrl = GetDataText(result),
                        FileName = string.IsNullOrEmpty(result.Name) ? "download" : result.Name
                    };
                }

                throw new Exception($"生成下载链接失败: {GetDataText(result)}");
            }
            catch (Exception ex)
            {
                throw new Exception("生成下载链接失败: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// 下载结果文件（同步方式，内部调用 <see cref="DownloadFileAsync"/>）
        /// </summary>
        /// <param name="downloadUrl">下载链接</param>
        /// <param name="savePath">保存路径（可选，如果不指定则返回字节数组）</param>
        /// <returns>如果指定了保存路径则返回文件路径（string），否则返回文件字节数组（byte[]）</returns>
        public object DownloadFile(string downloadUrl, string savePath = null)
        {
            return DownloadFileAsync(downloadUrl, savePath, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 下载结果文件（异步方式）
        /// </summary>
        /// <param name="downloadUrl">下载链接</param>
        /// <param name="savePath">保存路径（可选，如果不指定则返回字节数组）</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>如果指定了保存路径则返回文件路径（string），否则返回文件字节数组（byte[]）</returns>
        public async Task<object> DownloadFileAsync(string downloadUrl, string savePath = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(downloadUrl))
            {
                throw new ArgumentException("下载链接不能为空");
            }

            var http = new HttpRequestClass();
            http.Open(downloadUrl, HttpMethod.Get);

            try
            {
                await http.SendAsync(null, cancellationToken).ConfigureAwait(false);

                var response = http.GetResponse();
                // 使用原始字节数据，而不是字符串
                byte[] fileBytes = response.rawResult ?? Encoding.UTF8.GetBytes(response.Body ?? string.Empty);

                if (!string.IsNullOrWhiteSpace(savePath))
                {
                    // 确保目录存在
                    var directory = Path.GetDirectoryName(savePath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    File.WriteAllBytes(savePath, fileBytes);
                    return savePath;
                }

                return fileBytes;
            }
            catch (Exception ex)
            {
                throw new Exception("下载文件失败: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// 清理任务（同步方式，内部调用 <see cref="ClearAsync"/>）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <returns>是否清理成功</returns>
        public bool Clear(string taskId)
        {
            return ClearAsync(taskId, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 清理任务（异步方式）
        /// </summary>
        /// <param name="taskId">任务ID</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>是否清理成功</returns>
        public async Task<bool> ClearAsync(string taskId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(taskId))
            {
                throw new ArgumentException("任务ID不能为空");
            }

            var http = new HttpRequestClass();
            http.Open($"{UmiUrl}/api/doc/clear/{taskId}", HttpMethod.Get);

            try
            {
                await http.SendAsync(null, cancellationToken).ConfigureAwait(false);

                var response = http.GetResponse();
                var result = JsonSerializer.Deserialize<ApiResponse>(response.Body);

                return result != null && result.Code == 100;
            }
            catch (Exception ex)
            {
                throw new Exception("清理任务失败: " + ex.Message, ex);
            }
        }

        /// <summary>
        /// 完整的文档识别流程：上传 -> 等待完成 -> 获取文本 -> 下载 -> 清理（同步方式，内部调用 <see cref="RecognizeAsync"/>）
        /// </summary>
        /// <param name="filePath">文档文件路径</param>
        /// <param name="options">配置参数（可选）</param>
        /// <param name="fileTypes">结果文件类型数组（可选，默认 pdfLayered）</param>
        /// <param name="savePath">
        /// 结果文件保存路径（可选）。
        /// - 为空时：自动在同目录生成「原文件名_ocr.pdf」
        /// - 不为空时：保存到指定路径
        /// </param>
        /// <param name="pollInterval">轮询间隔（毫秒），默认 1000</param>
        /// <param name="timeout">超时时间（毫秒），默认 300000（5分钟）</param>
        /// <param name="autoClear">是否自动清理任务，默认 true</param>
        /// <returns>
        /// 返回 <see cref="DocRecognizeResult"/>：
        /// - 想要路径：使用 result.SavedFilePath
        /// - 想要内容：使用 result.TextContent（识别文本）
        /// - 想要下载链接或任务ID：使用 result.DownloadUrl / result.TaskId
        /// </returns>
        public DocRecognizeResult Recognize(
            string filePath,
            Dictionary<string, object> options = null,
            List<string> fileTypes = null,
            string savePath = null,
            int pollInterval = 1000,
            int timeout = 300000,
            bool autoClear = true)
        {
            return RecognizeAsync(filePath, options, fileTypes, savePath, pollInterval, timeout, autoClear, CancellationToken.None)
                .GetAwaiter().GetResult();
        }

        /// <summary>
        /// 完整的文档识别流程：上传 -> 等待完成 -> 获取文本 -> 下载 -> 清理（异步方式）
        /// </summary>
        /// <param name="filePath">文档文件路径</param>
        /// <param name="options">配置参数（可选）</param>
        /// <param name="fileTypes">结果文件类型数组（可选，默认 pdfLayered）</param>
        /// <param name="savePath">
        /// 结果文件保存路径（可选）。
        /// - 为空时：自动在同目录生成「原文件名_ocr.pdf」
        /// - 不为空时：保存到指定路径
        /// </param>
        /// <param name="pollInterval">轮询间隔（毫秒），默认 1000</param>
        /// <param name="timeout">超时时间（毫秒），默认 300000（5分钟）</param>
        /// <param name="autoClear">是否自动清理任务，默认 true</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>
        /// 返回 <see cref="DocRecognizeResult"/>：
        /// - 想要路径：使用 result.SavedFilePath
        /// - 想要内容：使用 result.TextContent（识别文本）
        /// - 想要下载链接或任务ID：使用 result.DownloadUrl / result.TaskId
        /// </returns>
        public async Task<DocRecognizeResult> RecognizeAsync(
            string filePath,
            Dictionary<string, object> options = null,
            List<string> fileTypes = null,
            string savePath = null,
            int pollInterval = 1000,
            int timeout = 300000,
            bool autoClear = true,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("文件路径不能为空", nameof(filePath));
            }

            string taskId = null;
            try
            {
                // 1. 上传文件
                taskId = await UploadAsync(filePath, options, cancellationToken).ConfigureAwait(false);

                // 2. 等待任务完成（先获取完整状态，确保成功）
                await WaitForCompletionAsync(taskId, pollInterval, timeout, cancellationToken).ConfigureAwait(false);

                // 3. 获取识别文本内容（format = text）
                string textContent = null;
                try
                {
                    var textResult = await GetResultAsync(taskId, isData: true, isUnread: true, format: "text", cancellationToken: cancellationToken).ConfigureAwait(false);
                    textContent = textResult.Data?.ToString();
                }
                catch
                {
                    // 文本获取失败不影响文件下载，忽略即可
                }

                // 4. 获取下载链接
                var downloadInfo = await DownloadAsync(taskId, fileTypes, cancellationToken: cancellationToken).ConfigureAwait(false);
                string downloadUrl = downloadInfo.DownloadUrl;

                // 5. 计算默认保存路径（如果未指定）
                if (string.IsNullOrWhiteSpace(savePath))
                {
                    var dir = Path.GetDirectoryName(filePath);
                    if (string.IsNullOrEmpty(dir))
                    {
                        dir = Environment.CurrentDirectory;
                    }

                    var nameWithoutExt = Path.GetFileNameWithoutExtension(filePath);
                    // 默认按照 pdfLayered 结果，使用 .pdf 后缀
                    savePath = Path.Combine(dir, nameWithoutExt + "_ocr.pdf");
                }

                // 6. 下载文件到本地
                await DownloadFileAsync(downloadUrl, savePath, cancellationToken).ConfigureAwait(false);

                // 7. 返回统一结果对象
                return new DocRecognizeResult
                {
                    TaskId = taskId,
                    DownloadUrl = downloadUrl,
                    SavedFilePath = savePath,
                    TextContent = textContent
                };
            }
            finally
            {
                // 8. 清理任务（即使已取消也尝试清理）
                if (autoClear && !string.IsNullOrWhiteSpace(taskId))
                {
                    try
                    {
                        await ClearAsync(taskId, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch
                    {
                        // 忽略清理错误
                    }
                }
            }
        }
    }
}
