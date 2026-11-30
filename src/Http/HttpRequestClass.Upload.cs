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
        /// <summary>
        /// 添加文件到请求（用于文件上传）
        /// </summary>
        /// <param name="fieldName">表单字段名</param>
        /// <param name="filePath">文件路径</param>
        /// <param name="contentType">文件内容类型（可选）</param>
        /// <param name="fileName">自定义文件名（可选）</param>
        public HttpRequestClass AddFile(string fieldName, string filePath, string contentType = null, string fileName = null)
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException($"File not found: {filePath}");

            var fileInfo = new FileInfo(filePath);
            var fileContent = new FileUploadContent
            {
                FieldName = fieldName,
                FilePath = filePath,
                FileName = fileName ?? fileInfo.Name,
                ContentType = contentType ?? GetMimeType(fileInfo.Extension)
            };

            _requestParams.Files.Add(fileContent);
            return this;
        }

        /// <summary>
        /// 添加文件流到请求（用于文件上传）
        /// </summary>
        /// <param name="fieldName">表单字段名</param>
        /// <param name="stream">文件流</param>
        /// <param name="fileName">文件名</param>
        /// <param name="contentType">文件内容类型</param>
        public HttpRequestClass AddFile(string fieldName, Stream stream, string fileName, string contentType)
        {
            if (stream == null || !stream.CanRead)
                throw new ArgumentException("Invalid stream");

            var fileContent = new FileUploadContent
            {
                FieldName = fieldName,
                FileStream = stream,
                FileName = fileName,
                ContentType = contentType
            };

            _requestParams.Files.Add(fileContent);
            return this;
        }

        /// <summary>
        /// 添加字节数组文件（用于文件上传）
        /// </summary>
        /// <param name="fieldName">表单字段名</param>
        /// <param name="data">文件数据</param>
        /// <param name="fileName">文件名</param>
        /// <param name="contentType">文件内容类型</param>
        public HttpRequestClass AddFile(string fieldName, byte[] data, string fileName, string contentType)
        {
            if (data == null || data.Length == 0)
                throw new ArgumentException("Invalid file data");

            var fileContent = new FileUploadContent
            {
                FieldName = fieldName,
                FileData = data,
                FileName = fileName,
                ContentType = contentType
            };

            _requestParams.Files.Add(fileContent);
            return this;
        }

        /// <summary>
        /// 清除所有已添加的文件
        /// </summary>
        public HttpRequestClass ClearFiles()
        {
            _requestParams.Files.Clear();
            return this;
        }

        // 获取文件扩展名对应的MIME类型
        private string GetMimeType(string extension)
        {
            if (string.IsNullOrEmpty(extension))
                return "application/octet-stream";

            extension = extension.ToLowerInvariant();

            return extension switch
            {
                ".jpg" => "image/jpeg",
                ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                ".txt" => "text/plain",
                ".pdf" => "application/pdf",
                ".doc" => "application/msword",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xls" => "application/vnd.ms-excel",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ".zip" => "application/zip",
                ".mp3" => "audio/mpeg",
                ".mp4" => "video/mp4",
                _ => "application/octet-stream"
            };
        }
    }
}
