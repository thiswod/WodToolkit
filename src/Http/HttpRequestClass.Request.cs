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
    public partial class HttpRequestClass
    {
        private void ConfigureClient(HttpClient client)
        {
            // 1. 设置超时
            client.Timeout = TimeSpan.FromSeconds(_requestParams.Timeout);

            // 2. 【修复】使用安全方式设置User-Agent - 放在这里！
            if (!string.IsNullOrEmpty(_requestParams.UserAgent))
            {
                // ✅ 正确用法：跳过严格验证
                client.DefaultRequestHeaders.TryAddWithoutValidation(
                    "User-Agent",
                    _requestParams.UserAgent
                );
            }
        }


        private HttpRequestMessage CreateRequest()
        {
            var request = new HttpRequestMessage
            {
                RequestUri = new Uri(_requestParams.Url),
                Method = _requestParams.Method
            };

            return request;
        }
        // 4. 独立的SetRequestHeaders方法实现
        private void SetRequestHeaders(HttpRequestMessage request)
        {
            // 1. 处理Cookie头（Cookie 头必须使用原始值，不能做 URL 编码）
            var cookieString = _requestParams.CookieManager.GetRawCookieString();
            if (!string.IsNullOrEmpty(cookieString))
            {
                request.Headers.TryAddWithoutValidation("Cookie", cookieString);
            }

            // 2. 添加常规自定义请求头
            foreach (var header in _requestParams.HeadersArray)
            {
                try
                {
                    ApplyRequestHeader(request, header.Key, header.Value);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"头设置错误 [{header.Key}]: {ex.Message}");
                }
            }

            // 3. 添加临时请求头（优先级高于常规头）
            lock (_lock)
            {
                foreach (var header in _temporaryHeaders)
                {
                    try
                    {
                        // 先移除同名的头（如果有）
                        request.Headers.Remove(header.Key);
                        request.Content?.Headers.Remove(header.Key);

                        // 添加新的临时头
                        ApplyRequestHeader(request, header.Key, header.Value);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"临时头设置错误 [{header.Key}]: {ex.Message}");
                    }
                }
            }

            // 4. 自动补全默认协议头（如果需要，已存在则不重复添加）
            if (_requestParams.CompleteProtocolHeaders)
            {
                AddHeaderIfMissing(request, "Accept", "*/*");
                AddHeaderIfMissing(request, "Accept-Language", "zh-cn");
                AddHeaderIfMissing(request, "Referer", _requestParams.Url);
                //AddHeaderIfMissing(request, "Pragma", "no-cache");
                AddHeaderIfMissing(request, "Connection", "Keep-Alive");
            }
        }

        /// <summary>
        /// 设置请求头；Content-Type 等内容头会自动写入 request.Content.Headers
        /// </summary>
        private static void ApplyRequestHeader(HttpRequestMessage request, string name, string value)
        {
            if (request.Headers.TryAddWithoutValidation(name, value))
                return;

            if (request.Content == null)
                return;

            // 内容头（如 Content-Type）不能加到 request.Headers，先移除默认值再写入 Content.Headers
            request.Content.Headers.Remove(name);
            request.Content.Headers.TryAddWithoutValidation(name, value);
        }

        /// <summary>
        /// 仅在请求头不存在时添加，避免出现 Accept: application/json, */* 这类重复值
        /// </summary>
        private static void AddHeaderIfMissing(HttpRequestMessage request, string name, string value)
        {
            if (!request.Headers.Contains(name))
            {
                request.Headers.TryAddWithoutValidation(name, value);
            }
        }
        private Dictionary<string, string> GetRequestHeaders()
        {
            var headers = new Dictionary<string, string>();

            // 添加自定义头
            if (!string.IsNullOrEmpty(_requestParams.Headers))
            {
                foreach (var line in _requestParams.Headers.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.Contains(':'))
                    {
                        var parts = line.Split(':', 2);
                        headers[parts[0].Trim()] = parts[1].Trim();
                    }
                }
            }

            // 添加数组头
            foreach (var header in _requestParams.HeadersArray)
            {
                headers[header.Key] = header.Value;
            }

            // 添加 Cookie
            var cookieString = _requestParams.CookieManager.GetRawCookieString();
            if (!string.IsNullOrEmpty(cookieString))
            {
                headers["Cookie"] = cookieString;
            }

            // 添加默认协议头
            if (_requestParams.CompleteProtocolHeaders)
            {
                AddDefaultHeaders(headers);
            }

            return headers;
        }
        /// <summary>
        /// 添加单个请求头
        /// </summary>
        public HttpRequestClass SetRequestHeader(string name, string value)
        {
            _requestParams.HeadersArray[name] = value;
            return this;
        }
        /// <summary>
        /// 设置是否跟随重定向（false禁止重定向）(默认禁止)
        /// </summary>
        public HttpRequestClass SetFollowLocation(bool follow)
        {
            _requestParams.FollowLocation = follow;
            return this;
        }
        private void AddDefaultHeaders(Dictionary<string, string> headers)
        {
            var defaults = new Dictionary<string, string>
            {
                ["Accept"] = "*/*",
                ["Accept-Language"] = "zh-cn",
                ["Referer"] = _requestParams.Url,
                ["Pragma"] = "no-cache",
                ["Connection"] = "Keep-Alive"
            };

            // 添加缺失的默认头
            foreach (var def in defaults)
            {
                if (!headers.ContainsKey(def.Key))
                {
                    headers[def.Key] = def.Value;
                }
            }

            // 确保有 UserAgent
            if (!headers.ContainsKey("User-Agent") && string.IsNullOrEmpty(_requestParams.UserAgent))
            {
                headers["User-Agent"] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/91.0.4472.124 Safari/537.36";
            }
        }

        // 智能设置请求内容
        private void SetRequestContent(HttpRequestMessage request, object data)
        {
            // 如果有文件上传，使用multipart/form-data格式
            if (_requestParams.Files.Count > 0)
            {
                var multipartContent = new MultipartFormDataContent();

                // 添加普通表单字段
                AddFormDataContent(multipartContent, data);

                // 添加文件内容
                AddFileContent(multipartContent);

                request.Content = multipartContent;
            }
            else
            {
                // 没有文件上传时，使用普通内容格式
                SetRegularContent(request, data);
            }
        }
        private void AddFormDataContent(MultipartFormDataContent multipartContent, object data)
        {
            if (data == null) return;

            switch (data)
            {
                case string str:
                    // 处理字符串形式的表单数据
                    var formData = ParseFormData(str);
                    foreach (var field in formData)
                    {
                        multipartContent.Add(new StringContent(field.Value), field.Key);
                    }
                    break;

                case Dictionary<string, string> dict:
                    foreach (var field in dict)
                    {
                        multipartContent.Add(new StringContent(field.Value), field.Key);
                    }
                    break;

                case IDictionary<string, string> idict:
                    foreach (var field in idict)
                    {
                        multipartContent.Add(new StringContent(field.Value), field.Key);
                    }
                    break;

                default:
                    // 其他对象自动序列化为JSON
                    var json = JsonSerializer.Serialize(data);
                    multipartContent.Add(new StringContent(json, Encoding.UTF8, "application/json"), "json_data");
                    break;
            }
        }
        // 添加文件内容到multipart
        private void AddFileContent(MultipartFormDataContent multipartContent)
        {
            foreach (var file in _requestParams.Files)
            {
                HttpContent fileContent;

                if (file.FileStream != null)
                {
                    // 处理流类型文件
                    fileContent = new StreamContent(file.FileStream);
                }
                else if (file.FileData != null)
                {
                    // 处理字节数组类型文件
                    fileContent = new ByteArrayContent(file.FileData);
                }
                else
                {
                    // 处理文件路径类型文件
                    var fileBytes = File.ReadAllBytes(file.FilePath);
                    fileContent = new ByteArrayContent(fileBytes);
                }

                // 设置内容类型
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);

                // 添加到multipart
                multipartContent.Add(fileContent, file.FieldName, file.FileName);
            }
        }
        // 设置普通请求内容
        private void SetRegularContent(HttpRequestMessage request, object data)
        {
            if (data == null) return;

            switch (data)
            {
                case string str:
                    request.Content = new StringContent(str, Encoding.UTF8, LooksLikeJson(str) ? "application/json" : "text/plain");
                    break;

                case Dictionary<string, string> formData:
                    request.Content = new FormUrlEncodedContent(formData);
                    break;

                case byte[] bytes:
                    request.Content = new ByteArrayContent(bytes);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    break;

                case Stream stream:
                    request.Content = new StreamContent(stream);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    break;

                default:
                    var json = JsonSerializer.Serialize(data);
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    break;
            }
        }

        // 简单判断字符串是否为 JSON 对象/数组
        private static bool LooksLikeJson(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            var trimmed = text.TrimStart();
            return trimmed.StartsWith("{") || trimmed.StartsWith("[");
        }
        // 解析字符串形式的表单数据
        private Dictionary<string, string> ParseFormData(string formData)
        {
            var result = new Dictionary<string, string>();

            if (string.IsNullOrWhiteSpace(formData))
                return result;

            var pairs = formData.Split('&');
            foreach (var pair in pairs)
            {
                var parts = pair.Split('=');
                if (parts.Length == 2)
                {
                    var key = Uri.UnescapeDataString(parts[0]);
                    var value = Uri.UnescapeDataString(parts[1]);
                    result[key] = value;
                }
            }

            return result;
        }
    }
}
