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
    /// 文件上传内容类
    /// </summary>
    public class FileUploadContent
    {
        /// <summary>
        /// 表单字段名
        /// </summary>
        public string FieldName { get; set; }
        /// <summary>
        /// 文件路径
        /// </summary>
        public string FilePath { get; set; }
        /// <summary>
        /// 文件流
        /// </summary>
        public Stream FileStream { get; set; }
        /// <summary>
        /// 文件数据字节数组
        /// </summary>
        public byte[] FileData { get; set; }
        /// <summary>
        /// 文件名
        /// </summary>
        public string FileName { get; set; }
        /// <summary>
        /// 内容类型（MIME类型）
        /// </summary>
        public string ContentType { get; set; }
    }
}
